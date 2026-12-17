using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

Console.OutputEncoding = Encoding.UTF8;

static string GetOption(string[] args, string cliPrefix, string[] envNames, string defaultValue)
{
    foreach (var arg in args)
    {
        if (arg.StartsWith(cliPrefix, StringComparison.OrdinalIgnoreCase))
        {
            var val = arg[cliPrefix.Length..];
            if (!string.IsNullOrWhiteSpace(val))
            {
                return val;
            }
        }
    }

    foreach (var envName in envNames)
    {
        var envVal = Environment.GetEnvironmentVariable(envName);
        if (!string.IsNullOrWhiteSpace(envVal))
        {
            return envVal;
        }
    }

    return defaultValue;
}

static int Grade(string answerText)
{
    var length = answerText.Trim().Length;
    if (length >= 80) return 10;
    if (length >= 40) return 8;
    if (length >= 12) return 6;
    return 3;
}

var hostName = GetOption(args, "--RabbitMq:HostName=", ["RabbitMq__HostName", "RabbitMQ__HostName"], "localhost");
var workerName = GetOption(args, "--Worker:Name=", ["WORKER_NAME", "Worker__Name"], "W1");
var delayRaw = GetOption(args, "--Worker:DelaySeconds=", ["GRADING_DELAY_SECONDS", "Worker__DelaySeconds"], "2");
var delaySeconds = int.TryParse(delayRaw, out var parsedDelay) && parsedDelay > 0 ? parsedDelay : 2;

var cts = new CancellationTokenSource();
var ctsDisposed = 0;

void RequestStop()
{
    if (Volatile.Read(ref ctsDisposed) == 0)
    {
        try
        {
            cts.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }
    }
}

ConsoleCancelEventHandler cancelHandler = (_, e) =>
{
    e.Cancel = true;
    RequestStop();
};
EventHandler processExitHandler = (_, _) => RequestStop();

Console.CancelKeyPress += cancelHandler;
AppDomain.CurrentDomain.ProcessExit += processExitHandler;

var factory = new ConnectionFactory
{
    HostName = hostName,
    AutomaticRecoveryEnabled = true,
    NetworkRecoveryInterval = TimeSpan.FromSeconds(10)
};

await using var connection = await factory.CreateConnectionAsync($"Grading.Worker-{workerName}");
await using var channel = await connection.CreateChannelAsync();

await channel.QueueDeclareAsync(
    queue: MessagingNames.GradingQueue,
    durable: true,
    exclusive: false,
    autoDelete: false,
    arguments: new Dictionary<string, object?> { ["x-max-priority"] = 3 });

// Gioi han moi worker chi giu toi da 1 bai chua ack de chia deu khi chay nhieu worker (BT2)
await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: 1, global: false);

var totalGraded = 0;
var consumer = new AsyncEventingBasicConsumer(channel);

consumer.ReceivedAsync += async (_, ea) =>
{
    var rawJson = Encoding.UTF8.GetString(ea.Body.Span);
    GradingJobMessage? job = null;

    try
    {
        job = JsonSerializer.Deserialize<GradingJobMessage>(rawJson);
    }
    catch (JsonException)
    {
        // JSON hong -> nack requeue=false
    }

    if (job is null ||
        job.SubmissionId <= 0 ||
        string.IsNullOrWhiteSpace(job.StudentId) ||
        string.IsNullOrWhiteSpace(job.AnswerText))
    {
        Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] [{workerName}] Thong diep hong, tu choi (nack, requeue=false): {rawJson}");
        await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false, cancellationToken: CancellationToken.None);
        return;
    }

    var redeliveredFlag = ea.Redelivered ? " GIAO LAI" : string.Empty;
    Console.WriteLine(
        $"[{DateTime.Now:HH:mm:ss}] [{workerName}] Nhan #{job.SubmissionId} (priority={job.Priority}){redeliveredFlag}, cham {delaySeconds}s...");

    try
    {
        await Task.Delay(TimeSpan.FromSeconds(delaySeconds), cts.Token);
    }
    catch (OperationCanceledException) when (cts.IsCancellationRequested)
    {
        Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] [{workerName}] Dung giua chung khi dang cham #{job.SubmissionId}, chua ack.");
        return;
    }

    var score = Grade(job.AnswerText);
    await channel.BasicAckAsync(ea.DeliveryTag, multiple: false, cancellationToken: CancellationToken.None);
    var count = Interlocked.Increment(ref totalGraded);

    Console.WriteLine(
        $"[{DateTime.Now:HH:mm:ss}] [{workerName}] Da cham submission {job.SubmissionId}: score={score}, student={job.StudentId}, priority={job.Priority} (tong {count})");
};

var consumerTag = await channel.BasicConsumeAsync(
    queue: MessagingNames.GradingQueue,
    autoAck: false,
    consumer: consumer);

Console.WriteLine($"Grading.Worker [{workerName}] dang lang nghe hang doi {MessagingNames.GradingQueue} (host={hostName}, delay={delaySeconds}s).");
Console.WriteLine("Nhan Ctrl+C de dung worker.");

try
{
    await Task.Delay(Timeout.InfiniteTimeSpan, cts.Token);
}
catch (OperationCanceledException) when (cts.IsCancellationRequested)
{
    // Dung gon gang khi nhan tin hieu huy
}

if (channel.IsOpen)
{
    await channel.BasicCancelAsync(consumerTag, noWait: false, CancellationToken.None);
    await channel.CloseAsync(CancellationToken.None);
}

Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] [{workerName}] Da dung. Tong so bai da cham: {totalGraded}");

Console.CancelKeyPress -= cancelHandler;
AppDomain.CurrentDomain.ProcessExit -= processExitHandler;
Interlocked.Exchange(ref ctsDisposed, 1);
cts.Dispose();
