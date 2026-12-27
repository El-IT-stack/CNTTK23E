using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace QueuePractice;
public sealed record ConsumerMode(string Kind);
public sealed class QueueWorker(IConfiguration config, ILogger<QueueWorker> log, ConsumerMode mode) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var name = Environment.GetEnvironmentVariable("WORKER_NAME") ?? config["Worker:Name"] ?? "W1";
        var delay = double.Parse(Environment.GetEnvironmentVariable("GRADING_DELAY_SECONDS") ?? config["Worker:DelaySeconds"] ?? "2", System.Globalization.CultureInfo.InvariantCulture);
        var queue = mode.Kind == "task" ? "demo.task.queue" : "edusubmit.grading.jobs";
        var factory = new ConnectionFactory {
            HostName = config["RabbitMQ:HostName"] ?? "localhost",
            AutomaticRecoveryEnabled = true, NetworkRecoveryInterval = TimeSpan.FromSeconds(10)
        };
        await using var connection = await factory.CreateConnectionAsync(name, stoppingToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);
        await channel.QueueDeclareAsync(queue, true, false, false, cancellationToken: stoppingToken);
        await channel.BasicQosAsync(0, ushort.Parse(config["Worker:PrefetchCount"] ?? "1"), false, stoppingToken);
        var done = 0;
        var nacks = 0;
        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, ea) =>
        {
            try
            {
                // Parse while callback owns ea.Body; never retain the borrowed memory.
                using var doc = JsonDocument.Parse(ea.Body);
                var root = doc.RootElement;
                var priority = root.TryGetProperty("Priority", out var p) ? p.GetInt32() : 1;
                if (priority is < 1 or > 3) throw new FormatException("Priority ngoai 1..3");
                var id = root.GetProperty(mode.Kind == "task" ? "TaskId" : "SubmissionId").ToString();
                var text = root.GetProperty(mode.Kind == "task" ? "TaskName" : "AnswerText").GetString();
                if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(text)) throw new FormatException("Thieu noi dung");
                var student = mode.Kind == "task" ? "" : root.GetProperty("StudentId").GetString();
                log.LogInformation("[{Worker}] Nhan {Id} (priority={Priority}) {Redelivery}", name, id, priority, ea.Redelivered ? "GIAO LAI" : "");
                if (mode.Kind == "task" && text.StartsWith("tam-thoi") && !ea.Redelivered)
                {
                    nacks++;
                    await channel.BasicNackAsync(ea.DeliveryTag, false, true, stoppingToken);
                    log.LogWarning("[{Worker}] {Id} loi tam thoi -> nack requeue=true", name, id);
                    return;
                }
                await Task.Delay(TimeSpan.FromSeconds(mode.Kind == "task" && priority == 3 ? 1 : delay), stoppingToken);
                if (mode.Kind == "grading")
                {
                    var score = text.Length switch { >= 80 => 10, >= 40 => 8, >= 12 => 6, _ => 3 };
                    log.LogInformation("[{Worker}] Da cham submission {Id}: score={Score}, student={Student}, priority={Priority}", name, id, score, student, priority);
                }
                else if (mode.Kind == "notification") log.LogInformation("[Notification] Ghi nhat ky: submission {Id} cua {Student}", id, student);
                else log.LogInformation("[{Worker}] Xong {Id} -> ack", name, id);
                await channel.BasicAckAsync(ea.DeliveryTag, false, stoppingToken);
                done++;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { /* Closing connection requeues unacked delivery. */ }
            catch (Exception ex) when (ex is JsonException or FormatException or KeyNotFoundException or InvalidOperationException)
            {
                if (mode.Kind == "grading" && config.GetValue<bool>("Lab:SlideFaults"))
                {
                    // PT1 reproduces the lecture's missing-ACK bug; closing this
                    // connection releases the delivery for a normal worker to reject.
                    log.LogError(ex, "[{Worker}] PT1 Lab:SlideFaults=true: worker loi; khong ACK/NACK, Unacked=1", name);
                    return;
                }
                nacks++;
                log.LogWarning(ex, "[{Worker}] Thong diep hong -> nack requeue=false", name);
                await channel.BasicNackAsync(ea.DeliveryTag, false, false, stoppingToken);
            }
            catch (Exception ex)
            {
                nacks++;
                log.LogError(ex, "[{Worker}] Loi tam thoi -> nack requeue=true", name);
                await Task.Delay(1000, stoppingToken);
                if (channel.IsOpen) await channel.BasicNackAsync(ea.DeliveryTag, false, true, stoppingToken);
            }
        };
        await channel.BasicConsumeAsync(queue, false, consumer, stoppingToken);
        log.LogInformation("[{Worker}] Dang lang nghe {Queue}; Ctrl+C de dung", name, queue);
        try { await Task.Delay(Timeout.Infinite, stoppingToken); }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
        finally { log.LogInformation("[{Worker}] Dung: {Done} viec xong, {Nacks} lan nack", name, done, nacks); }
    }
}
