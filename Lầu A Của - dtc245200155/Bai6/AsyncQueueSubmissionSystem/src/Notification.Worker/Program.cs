using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using RabbitMQ.Client.Exceptions;

Console.OutputEncoding = Encoding.UTF8;

// BT4: Notification.Worker lắng nghe CÙNG hàng đợi edusubmit.grading.jobs với Grading.Worker
// Mục đích: Kiểm chứng cơ chế Competing Consumers (mỗi thông điệp chỉ giao cho MỘT consumer trong cùng hàng đợi)
var workerName = args.Length > 0 && !string.IsNullOrWhiteSpace(args[0])
    ? args[0].Trim()
    : "Notification.Worker";

var rabbitOptions = LoadConfiguration();
var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web)
{
    PropertyNameCaseInsensitive = true
};

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    Console.WriteLine($"[{workerName}] Dang dung an toan...");
    cts.Cancel();
};

var factory = new ConnectionFactory
{
    HostName = rabbitOptions.HostName,
    Port = rabbitOptions.Port,
    UserName = rabbitOptions.UserName,
    Password = rabbitOptions.Password,
    VirtualHost = rabbitOptions.VirtualHost,
    ClientProvidedName = $"EduSubmit.{workerName}"
};

IConnection? connection = null;
IChannel? channel = null;

try
{
    Console.WriteLine($"[{workerName}] Dang ket noi RabbitMQ tai {rabbitOptions.HostName}:{rabbitOptions.Port}...");
    connection = await factory.CreateConnectionAsync(cts.Token);
    channel = await connection.CreateChannelAsync(cancellationToken: cts.Token);

    await channel.QueueDeclareAsync(
        queue: MessagingNames.GradingJobsQueue,
        durable: true,
        exclusive: false,
        autoDelete: false,
        arguments: null,
        cancellationToken: cts.Token);

    await channel.BasicQosAsync(
        prefetchSize: 0,
        prefetchCount: rabbitOptions.PrefetchCount,
        global: false,
        cancellationToken: cts.Token);

    var consumer = new AsyncEventingBasicConsumer(channel);

    consumer.ReceivedAsync += async (_, ea) =>
    {
        var rawJson = Encoding.UTF8.GetString(ea.Body.ToArray());
        try
        {
            var job = JsonSerializer.Deserialize<GradingJobMessage>(rawJson, jsonOptions);
            if (job is null || job.SubmissionId == Guid.Empty)
            {
                Console.WriteLine($"[{workerName}] [NACK requeue=false] Thong diep hong.");
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
                return;
            }

            Console.WriteLine(
                $"[{workerName}] Da nhan thong diep {job.SubmissionId} | SV: {job.StudentId} | Bai: {job.AssignmentId} | Priority: {job.Priority} -> Gui thong bao cho sinh vien!");
            await Task.Delay(TimeSpan.FromMilliseconds(500), cts.Token);
            await channel.BasicAckAsync(ea.DeliveryTag, multiple: false);
            Console.WriteLine($"[{workerName}] [ACK] Da xac nhan thong bao cho {job.SubmissionId}.");
        }
        catch (JsonException ex)
        {
            Console.WriteLine($"[{workerName}] [NACK requeue=false] JSON loi: {ex.Message}");
            await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
        }
    };

    await channel.BasicConsumeAsync(
        queue: MessagingNames.GradingJobsQueue,
        autoAck: false,
        consumer: consumer,
        cancellationToken: cts.Token);

    Console.WriteLine($"[{workerName}] Dang lang nghe cung hang doi '{MessagingNames.GradingJobsQueue}' (BT4 - Competing Consumers). Nhan Ctrl+C de dung.");

    try
    {
        await Task.Delay(Timeout.Infinite, cts.Token);
    }
    catch (OperationCanceledException) { }
}
catch (BrokerUnreachableException ex)
{
    Console.WriteLine($"[{workerName}] LOI ket noi RabbitMQ: {ex.Message}");
    Environment.ExitCode = 1;
}
finally
{
    if (channel is not null)
    {
        try { await channel.CloseAsync(); } catch { }
        await channel.DisposeAsync();
    }
    if (connection is not null)
    {
        try { await connection.CloseAsync(); } catch { }
        await connection.DisposeAsync();
    }
    Console.WriteLine($"[{workerName}] Da dong ket noi RabbitMQ.");
}

static RabbitMqOptions LoadConfiguration()
{
    var options = new RabbitMqOptions();
    var configPath = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
    if (File.Exists(configPath))
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(configPath));
        if (doc.RootElement.TryGetProperty("RabbitMQ", out var mq))
        {
            if (mq.TryGetProperty("HostName", out var host) && host.GetString() is { Length: > 0 } h)
                options.HostName = h;
            if (mq.TryGetProperty("Port", out var port) && port.TryGetInt32(out var p))
                options.Port = p;
            if (mq.TryGetProperty("UserName", out var user) && user.GetString() is { Length: > 0 } u)
                options.UserName = u;
            if (mq.TryGetProperty("Password", out var pass) && pass.GetString() is { Length: > 0 } pw)
                options.Password = pw;
            if (mq.TryGetProperty("VirtualHost", out var vhost) && vhost.GetString() is { Length: > 0 } vh)
                options.VirtualHost = vh;
            if (mq.TryGetProperty("PrefetchCount", out var prefetch) && prefetch.TryGetUInt16(out var pf))
                options.PrefetchCount = pf;
        }
    }

    if (Environment.GetEnvironmentVariable("RABBITMQ_HOST") is { Length: > 0 } envHost)
        options.HostName = envHost;
    if (int.TryParse(Environment.GetEnvironmentVariable("RABBITMQ_PORT"), out var envPort))
        options.Port = envPort;
    if (Environment.GetEnvironmentVariable("RABBITMQ_USER") is { Length: > 0 } envUser)
        options.UserName = envUser;
    if (Environment.GetEnvironmentVariable("RABBITMQ_PASSWORD") is { Length: > 0 } envPass)
        options.Password = envPass;
    if (Environment.GetEnvironmentVariable("RABBITMQ_VHOST") is { Length: > 0 } envVhost)
        options.VirtualHost = envVhost;
    if (ushort.TryParse(Environment.GetEnvironmentVariable("RABBITMQ_PREFETCH"), out var envPrefetch))
        options.PrefetchCount = envPrefetch;

    return options;
}
