using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

var hostName = Environment.GetEnvironmentVariable("RabbitMq__HostName")
    ?? Environment.GetEnvironmentVariable("RabbitMQ__HostName")
    ?? "localhost";
var workerName = Environment.GetEnvironmentVariable("WORKER_NAME")
    ?? (args.Length > 0 ? args[0] : "W1");
var delaySeconds = int.TryParse(Environment.GetEnvironmentVariable("GRADING_DELAY_SECONDS"), out var parsedDelay)
    ? parsedDelay
    : 2;
var workerRole = Environment.GetEnvironmentVariable("WORKER_ROLE") ?? "Grader";
var runSeconds = int.TryParse(Environment.GetEnvironmentVariable("WORKER_RUN_SECONDS"), out var parsedRun)
    ? parsedRun
    : 0;

var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);

var factory = new ConnectionFactory
{
    HostName = hostName,
    AutomaticRecoveryEnabled = true,
    NetworkRecoveryInterval = TimeSpan.FromSeconds(10)
};

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cts.Cancel();
};

await using var connection = await factory.CreateConnectionAsync($"Grading.Worker-{workerName}", cts.Token);
await using var channel = await connection.CreateChannelAsync(cancellationToken: cts.Token);

await channel.QueueDeclareAsync(
    queue: MessagingNames.GradingQueue,
    durable: true,
    exclusive: false,
    autoDelete: false,
    arguments: null,
    cancellationToken: cts.Token);

await channel.BasicQosAsync(
    prefetchSize: 0,
    prefetchCount: 1,
    global: false,
    cancellationToken: cts.Token);

var totalProcessed = 0;

var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (_, ea) =>
{
    var raw = Encoding.UTF8.GetString(ea.Body.ToArray());
    GradingJobMessage? job;

    try
    {
        job = JsonSerializer.Deserialize<GradingJobMessage>(raw, jsonOptions);
        if (job is null)
        {
            throw new JsonException("GradingJobMessage null.");
        }
    }
    catch (JsonException)
    {
        Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] [{workerName}] Thong diep hong -> BasicNack(requeue=false): {raw}");
        await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
        return;
    }

    if (string.Equals(workerRole, "Notification", StringComparison.OrdinalIgnoreCase))
    {
        var countNotif = Interlocked.Increment(ref totalProcessed);
        Console.WriteLine(
            $"[{DateTime.Now:HH:mm:ss}] [{workerName}:Notification] Ghi nhat ky thong bao cho submission {job.SubmissionId} (student={job.StudentId}) -> BasicAck (KHONG cham diem! tong={countNotif})");
        await channel.BasicAckAsync(ea.DeliveryTag, multiple: false);
        return;
    }

    var redeliveredNote = ea.Redelivered ? " [GIAO LAI]" : string.Empty;
    Console.WriteLine(
        $"[{DateTime.Now:HH:mm:ss}] [{workerName}] Nhan submission {job.SubmissionId} (student={job.StudentId}, priority={job.Priority}){redeliveredNote} -> dang cham {delaySeconds}s...");

    var trimmedLength = job.AnswerText.Trim().Length;
    var score = trimmedLength switch
    {
        >= 80 => 10,
        >= 40 => 8,
        >= 12 => 6,
        _ => 3
    };

    await Task.Delay(TimeSpan.FromSeconds(delaySeconds), cts.Token);

    var done = Interlocked.Increment(ref totalProcessed);
    Console.WriteLine(
        $"[{DateTime.Now:HH:mm:ss}] [{workerName}] Da cham submission {job.SubmissionId}: score={score}, student={job.StudentId}, priority={job.Priority} (tong={done})");

    await channel.BasicAckAsync(ea.DeliveryTag, multiple: false);
};

await channel.BasicConsumeAsync(
    queue: MessagingNames.GradingQueue,
    autoAck: false,
    consumer: consumer,
    cancellationToken: cts.Token);

Console.WriteLine(
    $"[{DateTime.Now:HH:mm:ss}] [{workerName}] ({workerRole}) Dang lang nghe '{MessagingNames.GradingQueue}' (delay={delaySeconds}s, prefetch=1). Nhan Ctrl+C de dung.");

try
{
    if (runSeconds > 0)
    {
        cts.CancelAfter(TimeSpan.FromSeconds(runSeconds));
    }
    await Task.Delay(Timeout.Infinite, cts.Token);
}
catch (OperationCanceledException)
{
    Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] [{workerName}] Dung worker. Tong da xu ly: {totalProcessed}");
}
