using System.Text.Json;
using EduSubmit.Contracts;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

public sealed class GradingWorker : BackgroundService
{
    private readonly ILogger<GradingWorker> logger;
    private readonly RabbitMqOptions options;

    public GradingWorker(
        ILogger<GradingWorker> logger,
        IOptions<RabbitMqOptions> options)
    {
        this.logger = logger;
        this.options = options.Value;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var factory = new ConnectionFactory
        {
            HostName = options.HostName,
            Port = options.Port,
            UserName = options.UserName,
            Password = options.Password,
            AutomaticRecoveryEnabled = true
        };

        await using var connection = await factory.CreateConnectionAsync(stoppingToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);

        await channel.QueueDeclareAsync(
            queue: QueueNames.Grading,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: stoppingToken);
        await channel.QueueDeclareAsync(
            queue: QueueNames.Results,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: stoppingToken);
        await channel.BasicQosAsync(0, 1, false, stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, eventArgs) =>
        {
            SubmissionJob? job = null;

            try
            {
                job = JsonSerializer.Deserialize<SubmissionJob>(eventArgs.Body.Span)
                    ?? throw new JsonException("Bai nop rong.");

                if (string.IsNullOrWhiteSpace(job.AnswerText))
                {
                    throw new InvalidOperationException(
                        "Bai nop thieu answerText; can kiem tra thu cong truoc khi ACK.");
                }

                await PublishResultAsync(channel, new GradingResult(
                    job.SubmissionId,
                    job.StudentCode,
                    "processing",
                    null,
                    "Worker dang cham bai.",
                    DateTimeOffset.UtcNow),
                    stoppingToken);

                logger.LogInformation(
                    "[Grading.Worker] dang cham {SubmissionId} cua {StudentCode}",
                    job.SubmissionId,
                    job.StudentCode);

                var delaySeconds = int.TryParse(
                    Environment.GetEnvironmentVariable("GRADING_DELAY_SECONDS"), out var configuredDelay)
                    ? Math.Clamp(configuredDelay, 1, 30)
                    : 2;
                await Task.Delay(TimeSpan.FromSeconds(delaySeconds), stoppingToken);
                var (score, feedback) = Grade(job.AnswerText);

                await PublishResultAsync(channel, new GradingResult(
                    job.SubmissionId,
                    job.StudentCode,
                    "graded",
                    score,
                    feedback,
                    DateTimeOffset.UtcNow),
                    stoppingToken);

                // ACK sau khi cham xong va da phat ket qua.
                await channel.BasicAckAsync(eventArgs.DeliveryTag, false, CancellationToken.None);
                logger.LogInformation(
                    "[Grading.Worker] da cham xong {SubmissionId}: {Score} diem; ACK",
                    job.SubmissionId,
                    score);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // Khong ACK khi dang dung ung dung.
            }
            catch (Exception exception)
            {
                logger.LogError(exception,
                    "[Grading.Worker] xu ly loi; giu Unacked de quan sat, dung worker se requeue");
            }
        };

        logger.LogInformation("[Grading.Worker] dang cho queue {QueueName}", QueueNames.Grading);
        await channel.BasicConsumeAsync(QueueNames.Grading, false, consumer, stoppingToken);
        await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
    }

    private static async Task PublishResultAsync(
        IChannel channel,
        GradingResult result,
        CancellationToken cancellationToken)
    {
        var body = JsonSerializer.SerializeToUtf8Bytes(result);
        await channel.BasicPublishAsync(
            string.Empty,
            QueueNames.Results,
            false,
            new BasicProperties { Persistent = true, ContentType = "application/json" },
            body,
            cancellationToken);
    }

    private static (int Score, string Feedback) Grade(string answerText)
        => answerText.Length switch
        {
            >= 160 => (10, "Bai nop day du, co lap luan va vi du ro rang."),
            >= 80 => (8, "Bai nop dung huong, can bo sung them vi du."),
            >= 30 => (6, "Bai nop co y chinh nhung con thieu giai thich."),
            _ => (3, "Bai nop qua ngan, can bo sung noi dung.")
        };

}
