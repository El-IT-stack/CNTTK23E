using System.Text;
using System.Text.Json;
using Messaging.Contracts;
using Microsoft.Extensions.Configuration;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

var config = new ConfigurationBuilder()
    .SetBasePath(AppContext.BaseDirectory)
    .AddJsonFile("appsettings.json", optional: true)
    .AddEnvironmentVariables()
    .Build();

var settings = RabbitMqSettings.FromValues(
    config["RabbitMq:HostName"],
    config["RabbitMq:Port"],
    config["RabbitMq:VirtualHost"],
    config["RabbitMq:UserName"],
    config["RabbitMq:Password"],
    config["RabbitMq:QueueName"]);

var factory = new ConnectionFactory
{
    HostName = settings.HostName,
    Port = settings.Port,
    VirtualHost = settings.VirtualHost,
    UserName = settings.UserName,
    Password = settings.Password,
    AutomaticRecoveryEnabled = true
};

await using var connection = await factory.CreateConnectionAsync();
await using var channel = await connection.CreateChannelAsync();

await channel.QueueDeclareAsync(
    queue: settings.QueueName,
    durable: true,
    exclusive: false,
    autoDelete: false);

await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: 1, global: false);

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cts.Cancel();
};

var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (_, ea) =>
{
    var json = Encoding.UTF8.GetString(ea.Body.Span);
    try
    {
        var task = JsonSerializer.Deserialize<TaskMessage>(json);
        if (task is null)
        {
            Console.WriteLine("[TaskProcessor] Invalid/null payload -> NACK (requeue: false)");
            await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
            return;
        }

        Console.WriteLine($"[TaskProcessor] Processing: {task.Title} ({task.TaskId}) for {task.DurationMs}ms...");
        await Task.Delay(task.DurationMs, cts.Token);

        await channel.BasicAckAsync(ea.DeliveryTag, multiple: false);
        Console.WriteLine($"[TaskProcessor] ACKed: {task.Title} ({task.TaskId})");
    }
    catch (OperationCanceledException)
    {
        await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: true);
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[TaskProcessor] Error: {ex.Message} -> NACK (requeue: false)");
        await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
    }
};

await channel.BasicConsumeAsync(
    queue: settings.QueueName,
    autoAck: false,
    consumer: consumer);

Console.WriteLine($"[TaskProcessor] Listening on '{settings.QueueName}' (prefetch=1, autoAck=false). Press Ctrl+C to stop.");

try
{
    await Task.Delay(Timeout.Infinite, cts.Token);
}
catch (OperationCanceledException)
{
    Console.WriteLine("[TaskProcessor] Shutting down...");
}
