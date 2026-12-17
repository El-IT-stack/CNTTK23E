using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

var hostName = Environment.GetEnvironmentVariable("RabbitMq__HostName") ?? "localhost";
var factory = new ConnectionFactory { HostName = hostName };

await using var connection = await factory.CreateConnectionAsync("Grading.Worker");
await using var channel = await connection.CreateChannelAsync();

await channel.QueueDeclareAsync(
    queue: MessagingNames.GradingQueue,
    durable: true,
    exclusive: false,
    autoDelete: false,
    arguments: null);
await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: 1, global: false);

using var stopping = new CancellationTokenSource();
Console.CancelKeyPress += OnCancelKeyPress;

var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (_, delivery) =>
{
    GradingJobMessage? job;
    try
    {
        job = JsonSerializer.Deserialize<GradingJobMessage>(
            Encoding.UTF8.GetString(delivery.Body.Span));
    }
    catch (JsonException exception)
    {
        Console.Error.WriteLine($"Thong diep khong hop le; nack, khong dua lai: {exception.Message}");
        await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: false);
        return;
    }

    if (job is null
        || string.IsNullOrWhiteSpace(job.StudentId)
        || string.IsNullOrWhiteSpace(job.AnswerText))
    {
        Console.Error.WriteLine("Thong diep thieu du lieu; nack, khong dua lai.");
        await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: false);
        return;
    }

    try
    {
        var score = Grade(job.AnswerText);
        await Task.Delay(TimeSpan.FromSeconds(2), stopping.Token);

        Console.WriteLine(
            $"Da cham submission {job.SubmissionId}: score={score}, student={job.StudentId}");

        // Xac nhan sau khi cham xong; loi trong luc xu ly se khong bi mat bai.
        await channel.BasicAckAsync(
            delivery.DeliveryTag,
            multiple: false,
            cancellationToken: stopping.Token);
    }
    catch (OperationCanceledException) when (stopping.IsCancellationRequested)
    {
        // Delivery is left unacked and will be returned to the queue when the channel closes.
    }
    catch (Exception exception)
    {
        Console.Error.WriteLine($"Loi cham submission {job.SubmissionId}; nack va dua lai: {exception.Message}");
        await channel.BasicNackAsync(
            delivery.DeliveryTag,
            multiple: false,
            requeue: true,
            cancellationToken: stopping.Token);
    }
};

await channel.BasicConsumeAsync(
    queue: MessagingNames.GradingQueue,
    autoAck: false,
    consumer: consumer,
    cancellationToken: stopping.Token);

Console.WriteLine($"Grading.Worker dang lang nghe hang doi {MessagingNames.GradingQueue}. Nhan Ctrl+C de dung worker.");
try
{
    await Task.Delay(Timeout.InfiniteTimeSpan, stopping.Token);
}
catch (OperationCanceledException) when (stopping.IsCancellationRequested)
{
    Console.WriteLine("Dang dung Grading.Worker...");
}
finally
{
    Console.CancelKeyPress -= OnCancelKeyPress;
}

return;

void OnCancelKeyPress(object? sender, ConsoleCancelEventArgs eventArgs)
{
    eventArgs.Cancel = true;
    stopping.Cancel();
}

static int Grade(string answerText) =>
    Math.Clamp(answerText.Trim().Length / 10, min: 0, max: 10);
