using System.Text;
using System.Text.Json;
using EduSubmit.Notifications;
using Grpc.Net.Client;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

var rabbitUri = Environment.GetEnvironmentVariable("RABBITMQ_URI") ?? "amqp://guest:guest@localhost:5672/";
var queue = Environment.GetEnvironmentVariable("EDUSUBMIT_GRADED_QUEUE") ?? "edusubmit.graded";
var notificationUrl = Environment.GetEnvironmentVariable("EDUSUBMIT_NOTIFICATION_URL") ?? "http://localhost:5002";
using var stopping = new CancellationTokenSource();
Console.CancelKeyPress += (_, eventArgs) =>
{
    eventArgs.Cancel = true;
    stopping.Cancel();
};

Console.WriteLine($"RabbitMQ worker consuming '{queue}'. Press Ctrl+C to stop.");
while (!stopping.IsCancellationRequested)
{
    try
    {
        var factory = new ConnectionFactory
        {
            Uri = new Uri(rabbitUri),
            AutomaticRecoveryEnabled = true,
            ClientProvidedName = "EduSubmit.RabbitMQWorker"
        };
        await using var connection = await factory.CreateConnectionAsync(stopping.Token);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: stopping.Token);
        await channel.QueueDeclareAsync(queue, durable: true, exclusive: false, autoDelete: false, cancellationToken: stopping.Token);
        await channel.BasicQosAsync(0, 1, false, stopping.Token);

        using var notificationChannel = GrpcChannel.ForAddress(notificationUrl);
        var notificationClient = new NotificationService.NotificationServiceClient(notificationChannel);
        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, delivery) =>
        {
            var messageBytes = delivery.Body.ToArray();
            try
            {
                var graded = JsonSerializer.Deserialize<GradedSubmissionEvent>(messageBytes)
                    ?? throw new InvalidDataException("The grading event was empty.");
                await notificationClient.SendNotificationAsync(new SendNotificationRequest
                {
                    StudentId = graded.StudentId,
                    Kind = NotificationKind.Graded,
                    Message = $"Submission {graded.SubmissionId} received score {graded.Score}/10. {graded.Feedback}"
                }, deadline: DateTime.UtcNow.AddSeconds(3), cancellationToken: stopping.Token);

                await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, cancellationToken: stopping.Token);
                Console.WriteLine($"Notified {graded.StudentId} about submission {graded.SubmissionId}.");
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                Console.Error.WriteLine($"Event processing failed; returning message to queue: {exception.Message}");
                await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: true, cancellationToken: stopping.Token);
            }
        };

        await channel.BasicConsumeAsync(queue, autoAck: false, consumer, cancellationToken: stopping.Token);
        await Task.Delay(Timeout.InfiniteTimeSpan, stopping.Token);
    }
    catch (OperationCanceledException) when (stopping.IsCancellationRequested)
    {
        break;
    }
    catch (Exception exception)
    {
        Console.Error.WriteLine($"RabbitMQ/API connection failed: {exception.Message}; retrying in 5 seconds.");
        try { await Task.Delay(TimeSpan.FromSeconds(5), stopping.Token); }
        catch (OperationCanceledException) when (stopping.IsCancellationRequested) { break; }
    }
}

Console.WriteLine("RabbitMQ worker stopped.");

sealed record GradedSubmissionEvent(int SubmissionId, int AssignmentId, string StudentId, int Score, string Feedback, string GradedAt);


