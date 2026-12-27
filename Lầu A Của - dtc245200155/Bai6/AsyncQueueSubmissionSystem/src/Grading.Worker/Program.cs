using System.Diagnostics;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using RabbitMQ.Client.Exceptions;

Console.OutputEncoding = Encoding.UTF8;

var workerName = args.Length > 0 && !string.IsNullOrWhiteSpace(args[0])
    ? args[0].Trim()
    : Environment.GetEnvironmentVariable("WORKER_NAME") ?? "W1";

var (rabbitOptions, apiBaseUrl) = LoadConfiguration();

var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web)
{
    PropertyNameCaseInsensitive = true
};

using var httpClient = new HttpClient
{
    BaseAddress = new Uri(apiBaseUrl),
    Timeout = TimeSpan.FromSeconds(5)
};

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    Console.WriteLine($"[{workerName}] Nhan tin hieu dung (Ctrl+C). Dang dong ket noi an toan...");
    cts.Cancel();
};

var factory = new ConnectionFactory
{
    HostName = rabbitOptions.HostName,
    Port = rabbitOptions.Port,
    UserName = rabbitOptions.UserName,
    Password = rabbitOptions.Password,
    VirtualHost = rabbitOptions.VirtualHost,
    ClientProvidedName = $"EduSubmit.Grading.Worker.{workerName}"
};

IConnection? connection = null;
IChannel? channel = null;

try
{
    Console.WriteLine($"[{workerName}] Dang ket noi RabbitMQ tai {rabbitOptions.HostName}:{rabbitOptions.Port}...");
    connection = await factory.CreateConnectionAsync(cts.Token);
    channel = await connection.CreateChannelAsync(cancellationToken: cts.Token);

    // Khai báo cùng hàng đợi durable với Submission.Api
    await channel.QueueDeclareAsync(
        queue: MessagingNames.GradingJobsQueue,
        durable: true,
        exclusive: false,
        autoDelete: false,
        arguments: null,
        cancellationToken: cts.Token);

    // Cấu hình prefetch (QoS): mỗi Worker chỉ nhận tối đa prefetchCount thông điệp chưa ACK
    await channel.BasicQosAsync(
        prefetchSize: 0,
        prefetchCount: rabbitOptions.PrefetchCount,
        global: false,
        cancellationToken: cts.Token);

    var consumer = new AsyncEventingBasicConsumer(channel);

    consumer.ReceivedAsync += async (_, ea) =>
    {
        var rawJson = Encoding.UTF8.GetString(ea.Body.ToArray());
        GradingJobMessage? job;

        // Trường hợp thông điệp JSON hỏng hoàn toàn -> NACK requeue = false
        try
        {
            job = JsonSerializer.Deserialize<GradingJobMessage>(rawJson, jsonOptions);
            if (job is null ||
                job.SubmissionId == Guid.Empty ||
                string.IsNullOrWhiteSpace(job.StudentId) ||
                string.IsNullOrWhiteSpace(job.AssignmentId))
            {
                throw new JsonException("Thieu truong dinh danh bat buoc trong GradingJobMessage.");
            }
        }
        catch (JsonException ex)
        {
            Console.WriteLine(
                $"[{workerName}] [NACK requeue=false] Thong diep hong (DeliveryTag={ea.DeliveryTag}): {ex.Message} | Raw='{rawJson}'");
            await channel.BasicNackAsync(deliveryTag: ea.DeliveryTag, multiple: false, requeue: false);
            return;
        }

        // PT3: Nếu thông điệp được giao lại sau khi Worker trước tắt đột ngột -> in rõ GIAO LAI
        var redeliverPrefix = ea.Redelivered ? "[GIAO LAI] " : string.Empty;
        Console.WriteLine(
            $"[{workerName}] {redeliverPrefix}Nhan bai nop {job.SubmissionId} | SV: {job.StudentId} | Bai: {job.AssignmentId} | Priority: {job.Priority} | Redelivered: {ea.Redelivered}");

        // PT1: Gửi thiếu answerText -> API vẫn trả 202, Worker báo lỗi và KHÔNG ACK -> giữ Unacked = 1 trên RabbitMQ
        if (string.IsNullOrWhiteSpace(job.AnswerText))
        {
            Console.WriteLine(
                $"[{workerName}] [LOI - PT1] Bai nop {job.SubmissionId} thieu answerText! Khong the cham va KHONG gui ACK -> thong diep giu o trang thai Unacked = 1 (DeliveryTag={ea.DeliveryTag}).");
            return;
        }

        var sw = Stopwatch.StartNew();
        try
        {
            // Giả lập thời gian chấm bài 2 giây
            await Task.Delay(TimeSpan.FromSeconds(2), cts.Token);

            // Mô phỏng lỗi tạm thời nếu AnswerText chứa "[TRANSIENT_ERROR]" và chưa giao lại
            if (job.AnswerText.Contains("[TRANSIENT_ERROR]", StringComparison.OrdinalIgnoreCase) && !ea.Redelivered)
            {
                throw new TransientGradingException("Loi tam thoi khi ket noi dich vu cham bai, can thu lai.");
            }

            // Thực hiện chấm bài
            var result = Grade(job, workerName);
            sw.Stop();

            // Cập nhật kết quả về Submission.Api nếu API đang chạy
            try
            {
                await httpClient.PostAsJsonAsync($"/api/submissions/{job.SubmissionId}/result", result, cts.Token);
            }
            catch
            {
                // Bỏ qua nếu API tạm thời không phản hồi
            }

            Console.WriteLine(
                $"[{workerName}] {redeliverPrefix}Cham xong {job.SubmissionId} | SV: {job.StudentId} | Priority: {job.Priority} | Diem: {result.Score}/10 | Nhan xet: {result.Feedback} | Thoi gian: {sw.ElapsedMilliseconds}ms");

            // Trường hợp 1: Xử lý thành công -> chỉ ACK sau khi chấm xong
            await channel.BasicAckAsync(deliveryTag: ea.DeliveryTag, multiple: false);
            Console.WriteLine($"[{workerName}] [ACK] Da xac nhan hoan thanh DeliveryTag={ea.DeliveryTag} ({job.SubmissionId}).");
        }
        catch (OperationCanceledException)
        {
            Console.WriteLine($"[{workerName}] Dung giua chung truoc khi ACK {job.SubmissionId}.");
        }
        catch (TransientGradingException ex)
        {
            // Trường hợp 2: Lỗi tạm thời -> NACK với requeue = true để giao lại xử lý
            Console.WriteLine(
                $"[{workerName}] [NACK requeue=true] Loi tam thoi voi {job.SubmissionId}: {ex.Message}");
            await channel.BasicNackAsync(deliveryTag: ea.DeliveryTag, multiple: false, requeue: true);
        }
        catch (Exception ex)
        {
            Console.WriteLine(
                $"[{workerName}] [NACK requeue=true] Loi ngoai le voi {job.SubmissionId}: {ex.Message}");
            await channel.BasicNackAsync(deliveryTag: ea.DeliveryTag, multiple: false, requeue: true);
        }
    };

    // Đăng ký lắng nghe hàng đợi với autoAck = false
    await channel.BasicConsumeAsync(
        queue: MessagingNames.GradingJobsQueue,
        autoAck: false,
        consumer: consumer,
        cancellationToken: cts.Token);

    Console.WriteLine(
        $"[{workerName}] Dang lang nghe hang doi '{MessagingNames.GradingJobsQueue}' (autoAck=false, prefetch={rabbitOptions.PrefetchCount}). Nhan Ctrl+C de dung.");

    try
    {
        await Task.Delay(Timeout.Infinite, cts.Token);
    }
    catch (OperationCanceledException)
    {
        // Thoát an toàn
    }
}
catch (BrokerUnreachableException ex)
{
    Console.WriteLine($"[{workerName}] LOI: Khong the ket noi RabbitMQ tai {rabbitOptions.HostName}:{rabbitOptions.Port}.");
    Console.WriteLine($"Chi tiet: {ex.Message}");
    Environment.ExitCode = 1;
}
finally
{
    if (channel is not null)
    {
        try { await channel.CloseAsync(); } catch { /* ignore */ }
        await channel.DisposeAsync();
    }
    if (connection is not null)
    {
        try { await connection.CloseAsync(); } catch { /* ignore */ }
        await connection.DisposeAsync();
    }
    Console.WriteLine($"[{workerName}] Da dong ket noi RabbitMQ.");
}

static GradingResult Grade(GradingJobMessage job, string workerName)
{
    var words = job.AnswerText.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
    var score = Math.Min(10.0, Math.Round(5.0 + Math.Min(words, 25) * 0.2, 1));
    var feedback = score >= 8.0
        ? "Bai lam tot, trinh bay day du."
        : score >= 6.5
            ? "Bai lam dat yeu cau co ban."
            : "Can bo sung them noi dung chi tiet.";

    return new GradingResult(
        SubmissionId: job.SubmissionId,
        Score: score,
        Feedback: feedback,
        GradedBy: workerName,
        GradedAt: DateTimeOffset.UtcNow);
}

static (RabbitMqOptions Options, string ApiBaseUrl) LoadConfiguration()
{
    var options = new RabbitMqOptions();
    var apiBaseUrl = "http://localhost:5060";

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
        if (doc.RootElement.TryGetProperty("ApiBaseUrl", out var url) && url.GetString() is { Length: > 0 } u2)
        {
            apiBaseUrl = u2;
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
    if (Environment.GetEnvironmentVariable("API_BASE_URL") is { Length: > 0 } envApiUrl)
        apiBaseUrl = envApiUrl;

    return (options, apiBaseUrl);
}

sealed class TransientGradingException(string message) : Exception(message);
