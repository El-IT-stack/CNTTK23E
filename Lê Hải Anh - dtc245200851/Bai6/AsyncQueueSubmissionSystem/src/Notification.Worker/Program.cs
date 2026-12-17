using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

// BT4 deliberately consumes the grading queue to demonstrate competing consumers.
using var shutdown = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; shutdown.Cancel(); };
var factory = new ConnectionFactory
{
    HostName = Environment.GetEnvironmentVariable("RabbitMq__HostName") ?? "localhost",
    AutomaticRecoveryEnabled = true
};
await using var connection = await factory.CreateConnectionAsync("Notification.Worker-BT4", shutdown.Token);
await using var channel = await connection.CreateChannelAsync(cancellationToken: shutdown.Token);
await channel.QueueDeclareAsync(MessagingNames.GradingQueue, durable: true,
    exclusive: false, autoDelete: false, arguments: null, cancellationToken: shutdown.Token);
await channel.BasicQosAsync(0, 1, false, shutdown.Token);
var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (_, delivery) =>
{
    GradingJobMessage? job;
    try { job = JsonSerializer.Deserialize<GradingJobMessage>(delivery.Body.Span); }
    catch (JsonException) { job = null; }
    if (job is null)
    {
        await channel.BasicNackAsync(delivery.DeliveryTag, false, false, shutdown.Token);
        return;
    }
    Console.WriteLine($"[Notification] Ghi nhat ky: submission {job.SubmissionId} cua {job.StudentId}");
    await channel.BasicAckAsync(delivery.DeliveryTag, false, shutdown.Token);
};
await channel.BasicConsumeAsync(MessagingNames.GradingQueue, autoAck: false,
    consumer: consumer, cancellationToken: shutdown.Token);
Console.WriteLine("[Notification] BT4 dang nghe CHUNG queue cham bai. Ctrl+C de dung thi nghiem.");
try { await Task.Delay(Timeout.InfiniteTimeSpan, shutdown.Token); }
catch (OperationCanceledException) when (shutdown.IsCancellationRequested) { }
