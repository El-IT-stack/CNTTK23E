using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

var hostName =
    Environment.GetEnvironmentVariable("RabbitMq__HostName") ?? "localhost";

var factory = new ConnectionFactory
{
    HostName = hostName,
    AutomaticRecoveryEnabled = true,
    NetworkRecoveryInterval = TimeSpan.FromSeconds(10)
};

await using var connection =
    await factory.CreateConnectionAsync("Notification.Worker");
await using var channel = await connection.CreateChannelAsync();

await channel.QueueDeclareAsync(
    MessagingNames.GradingQueue,
    durable: true,
    exclusive: false,
    autoDelete: false,
    arguments: null);

await channel.BasicQosAsync(
    prefetchSize: 0,
    prefetchCount: 1,
    global: false);

var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (_, ea) =>
{
    try
    {
        var json = Encoding.UTF8.GetString(ea.Body.Span);
        var job = JsonSerializer.Deserialize<GradingJobMessage>(json);
        if (job is null)
        {
            await channel.BasicNackAsync(
                ea.DeliveryTag,
                multiple: false,
                requeue: false);
            return;
        }

        Console.WriteLine(
            $"[Notification] Ghi nhat ky: submission {job.SubmissionId} " +
            $"cua {job.StudentId}");
        await channel.BasicAckAsync(ea.DeliveryTag, multiple: false);
    }
    catch (Exception exception)
    {
        Console.WriteLine($"[Notification] Loi tam thoi: {exception.Message}");
        await channel.BasicNackAsync(
            ea.DeliveryTag,
            multiple: false,
            requeue: true);
    }
};

await channel.BasicConsumeAsync(
    MessagingNames.GradingQueue,
    autoAck: false,
    consumer: consumer);

Console.WriteLine(
    "[Notification] Notification.Worker dang lang nghe " +
    $"{MessagingNames.GradingQueue}. Nhan Ctrl+C de dung.");

await Task.Delay(Timeout.InfiniteTimeSpan);
