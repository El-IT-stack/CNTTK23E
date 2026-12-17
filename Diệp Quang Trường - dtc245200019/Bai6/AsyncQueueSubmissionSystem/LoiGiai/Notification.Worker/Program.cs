using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

Console.OutputEncoding = Encoding.UTF8;

var rabbitMqHostName = Environment.GetEnvironmentVariable("RabbitMq__HostName")
    ?? Environment.GetEnvironmentVariable("RabbitMQ__HostName")
    ?? "localhost";

var factory = new ConnectionFactory
{
    HostName = rabbitMqHostName,
    AutomaticRecoveryEnabled = true,
    NetworkRecoveryInterval = TimeSpan.FromSeconds(10)
};

await using var connection = await factory.CreateConnectionAsync("Notification.Worker");
await using var channel = await connection.CreateChannelAsync();

// BT4 (Slide 60 & 62): co tinh nghe CUNG hang doi edusubmit.grading.jobs voi Grading.Worker
// de quan sat hien tuong competing consumers "chia nhau" mat thong diep thay vi cung nhan.
await channel.QueueDeclareAsync(
    queue: MessagingNames.GradingQueue,
    durable: true,
    exclusive: false,
    autoDelete: false,
    arguments: null);

await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: 1, global: false);

Console.WriteLine($"Notification.Worker (BT4) dang nghe CUNG hang doi '{MessagingNames.GradingQueue}' tai {rabbitMqHostName}...");

var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (_, ea) =>
{
    var json = Encoding.UTF8.GetString(ea.Body.Span);
    var job = JsonSerializer.Deserialize<GradingJobMessage>(json);
    if (job is not null)
    {
        Console.WriteLine($"[Notification] Ghi nhat ky: submission {job.SubmissionId} cua {job.StudentId}");
    }

    await channel.BasicAckAsync(ea.DeliveryTag, multiple: false);
};

await channel.BasicConsumeAsync(
    queue: MessagingNames.GradingQueue,
    autoAck: false,
    consumer: consumer);

using var stopCts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    stopCts.Cancel();
};

try
{
    await Task.Delay(Timeout.InfiniteTimeSpan, stopCts.Token);
}
catch (OperationCanceledException)
{
    Console.WriteLine("Notification.Worker da dung.");
}
