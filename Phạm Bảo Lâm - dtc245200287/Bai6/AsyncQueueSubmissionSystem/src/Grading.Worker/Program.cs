using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

var host = Environment.GetEnvironmentVariable("RabbitMq__HostName") ?? "localhost";
var delaySeconds = int.TryParse(Environment.GetEnvironmentVariable("GRADING_DELAY_SECONDS"), out var delay) ? Math.Max(0, delay) : 2;
var name = Environment.GetEnvironmentVariable("WORKER_NAME") ?? $"W{Environment.ProcessId}";
var factory = new ConnectionFactory { HostName = host, AutomaticRecoveryEnabled = true, NetworkRecoveryInterval = TimeSpan.FromSeconds(5) };
Console.WriteLine($"Grading.Worker [{name}] dang ket noi RabbitMQ tai {host}...");
await using var connection = await factory.CreateConnectionAsync();
connection.ConnectionShutdownAsync += (_, reason) => { Console.WriteLine($"[WARN] RabbitMQ connection lost: {reason.ReplyText}; auto-recovery will retry."); return Task.CompletedTask; };
connection.ConnectionRecoveryErrorAsync += (_, error) => { Console.WriteLine($"[RETRY] RabbitMQ reconnect attempt failed: {error.Exception.Message}"); return Task.CompletedTask; };
connection.RecoverySucceededAsync += (_, _) => { Console.WriteLine("[RECOVERED] RabbitMQ connection restored; consumer is active again."); return Task.CompletedTask; };
await using var channel = await connection.CreateChannelAsync();
await channel.QueueDeclareAsync(MessagingNames.GradingQueue, durable: true, exclusive: false, autoDelete: false);
await channel.BasicQosAsync(0, 1, false);
var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (_, ea) =>
{
    try
    {
        var job = JsonSerializer.Deserialize<GradingJobMessage>(Encoding.UTF8.GetString(ea.Body.Span));
        if (job is null) { Console.WriteLine("Thong diep hong -> nack, requeue=false"); await channel.BasicNackAsync(ea.DeliveryTag, false, false); return; }
        Console.WriteLine($"[{name}] Nhan #{job.SubmissionId} (priority={job.Priority}), cham {delaySeconds}s...");
        await Task.Delay(TimeSpan.FromSeconds(delaySeconds));
        var score = job.AnswerText.Length >= 80 ? 10 : job.AnswerText.Length >= 40 ? 8 : job.AnswerText.Length >= 12 ? 6 : 3;
        Console.WriteLine($"[{name}] Da cham submission {job.SubmissionId}: score={score}, student={job.StudentId}, priority={job.Priority}");
        await channel.BasicAckAsync(ea.DeliveryTag, false);
    }
    catch (JsonException ex) { Console.WriteLine($"JSON khong hop le -> nack, requeue=false: {ex.Message}"); await channel.BasicNackAsync(ea.DeliveryTag, false, false); }
    catch (Exception ex) { Console.WriteLine($"Loi xu ly tam thoi -> nack, requeue=true: {ex.Message}"); await channel.BasicNackAsync(ea.DeliveryTag, false, true); }
};
await channel.BasicConsumeAsync(MessagingNames.GradingQueue, autoAck: false, consumer);
Console.WriteLine($"Grading.Worker [{name}] dang lang nghe {MessagingNames.GradingQueue}. Ctrl+C de dung.");
var stopped = new TaskCompletionSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; stopped.TrySetResult(); };
await stopped.Task;
