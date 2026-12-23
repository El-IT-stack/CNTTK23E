using System.Text;
using System.Text.Json;
using Messaging.Contracts;
using Microsoft.Extensions.Hosting;
using RabbitMQ.Client;

var builder = Host.CreateApplicationBuilder(args);
var rabbit = builder.Configuration.GetSection("RabbitMQ");
var hostName = rabbit["HostName"] ?? "localhost";
var port = int.TryParse(rabbit["Port"], out var configuredPort) ? configuredPort : 5673;

var positionalArgs = args.Where(static argument => !argument.StartsWith("--", StringComparison.Ordinal)).ToArray();

if (positionalArgs.Length > 0 && (!int.TryParse(positionalArgs[0], out var parsedCount) || parsedCount < 0))
{
    Console.Error.WriteLine("Số lượng message phải là số nguyên không âm.");
    return 2;
}

var count = positionalArgs.Length > 0 ? int.Parse(positionalArgs[0]) : 5;
var taskName = positionalArgs.Length > 1 ? string.Join(' ', positionalArgs.Skip(1)) : "Cham bai";

try
{
    var factory = new ConnectionFactory { HostName = hostName, Port = port };
    await using var connection = await factory.CreateConnectionAsync();
    await using var channel = await connection.CreateChannelAsync();
    await channel.QueueDeclareAsync(QueueNames.TaskQueue, durable: true, exclusive: false, autoDelete: false, arguments: null);

    Console.WriteLine($"RabbitMQ: {hostName}:{port}; queue={QueueNames.TaskQueue}");
    for (var index = 1; index <= count; index++)
    {
        var message = new TaskMessage($"TASK-{index:0000}", taskName, 1, DateTimeOffset.UtcNow);
        var body = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(message));
        var properties = new BasicProperties
        {
            ContentType = "application/json",
            MessageId = message.TaskId,
            Persistent = true
        };

        await channel.BasicPublishAsync(string.Empty, QueueNames.TaskQueue, mandatory: true, basicProperties: properties, body: body);
        Console.WriteLine($"[sent] {message.TaskId} | {message.TaskName} | priority={message.Priority}");
    }

    Console.WriteLine($"Đã gửi {count} message; producer kết thúc.");
    return 0;
}
catch (Exception exception) when (exception is not OperationCanceledException)
{
    Console.Error.WriteLine($"Không thể gửi tới RabbitMQ {hostName}:{port}: {exception.Message}");
    return 1;
}



