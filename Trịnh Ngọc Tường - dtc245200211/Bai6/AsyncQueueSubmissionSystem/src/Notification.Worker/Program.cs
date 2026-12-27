
using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using System.Text.Json;

var hostName = Environment.GetEnvironmentVariable("RabbitMq__HostName") ?? "localhost";
var port = int.TryParse(Environment.GetEnvironmentVariable("RabbitMq__Port"), out var parsedPort) ? parsedPort : 5672;
var queue = Environment.GetEnvironmentVariable("RabbitMq__QueueName") ?? MessagingNames.GradingQueue;

await using var connection = await new ConnectionFactory { HostName = hostName, Port = port }.CreateConnectionAsync();
await using var channel = await connection.CreateChannelAsync();
await channel.QueueDeclareAsync(queue, true, false, false, null);
await channel.BasicQosAsync(0, 1, false);
var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (_, ea) =>
{
    try
    {
        var job = JsonSerializer.Deserialize<GradingJobMessage>(ea.Body.Span);
        Console.WriteLine($"[Notification] Nhan #{job?.SubmissionId} (student={job?.StudentId}, priority={job?.Priority})");
        await Task.Delay(2000);
        Console.WriteLine($"[Notification] Da ghi nhat ky thong bao submission {job?.SubmissionId}");
        await channel.BasicAckAsync(ea.DeliveryTag, false);
    }
    catch (JsonException)
    {
        await channel.BasicNackAsync(ea.DeliveryTag, false, false);
    }
};
await channel.BasicConsumeAsync(queue, false, consumer);
Console.WriteLine($"[Notification] Dang lang nghe {queue}");
Console.WriteLine("Nhan Ctrl+C de dung worker.");
await Task.Delay(Timeout.InfiniteTimeSpan);
