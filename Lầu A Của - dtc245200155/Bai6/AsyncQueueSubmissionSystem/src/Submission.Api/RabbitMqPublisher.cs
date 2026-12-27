using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;

namespace Submission.Api;

/// <summary>
/// Producer quản lý vòng đời Connection và Channel tới RabbitMQ,
/// gửi GradingJobMessage vào hàng đợi durable edusubmit.grading.jobs.
/// </summary>
public sealed class RabbitMqPublisher : IAsyncDisposable
{
    private readonly RabbitMqOptions _options;
    private readonly ILogger<RabbitMqPublisher> _logger;
    private readonly SemaphoreSlim _syncLock = new(1, 1);

    private IConnection? _connection;
    private IChannel? _channel;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public RabbitMqPublisher(IConfiguration configuration, ILogger<RabbitMqPublisher> logger)
    {
        _logger = logger;
        _options = new RabbitMqOptions();
        configuration.GetSection(RabbitMqOptions.SectionName).Bind(_options);

        // Cho phép ghi đè cấu hình bằng biến môi trường (tránh ghi cứng mật khẩu trong mã nguồn)
        if (Environment.GetEnvironmentVariable("RABBITMQ_HOST") is { Length: > 0 } envHost)
            _options.HostName = envHost;
        if (int.TryParse(Environment.GetEnvironmentVariable("RABBITMQ_PORT"), out var envPort))
            _options.Port = envPort;
        if (Environment.GetEnvironmentVariable("RABBITMQ_USER") is { Length: > 0 } envUser)
            _options.UserName = envUser;
        if (Environment.GetEnvironmentVariable("RABBITMQ_PASSWORD") is { Length: > 0 } envPass)
            _options.Password = envPass;
        if (Environment.GetEnvironmentVariable("RABBITMQ_VHOST") is { Length: > 0 } envVhost)
            _options.VirtualHost = envVhost;
    }

    private async Task<IChannel> EnsureChannelAsync(CancellationToken cancellationToken)
    {
        if (_connection is { IsOpen: true } && _channel is { IsOpen: true })
        {
            return _channel;
        }

        await DisposeCurrentAsync();

        var factory = new ConnectionFactory
        {
            HostName = _options.HostName,
            Port = _options.Port,
            UserName = _options.UserName,
            Password = _options.Password,
            VirtualHost = _options.VirtualHost,
            ClientProvidedName = "EduSubmit.Submission.Api"
        };

        _logger.LogInformation(
            "Dang ket noi RabbitMQ tai {Host}:{Port} (vhost: {VHost})...",
            _options.HostName, _options.Port, _options.VirtualHost);

        _connection = await factory.CreateConnectionAsync(cancellationToken);
        _channel = await _connection.CreateChannelAsync(cancellationToken: cancellationToken);

        // Khai báo hàng đợi durable (tồn tại qua khởi động lại broker)
        await _channel.QueueDeclareAsync(
            queue: MessagingNames.GradingJobsQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: cancellationToken);

        _logger.LogInformation(
            "Da ket noi RabbitMQ va khai bao hang doi durable '{Queue}'.",
            MessagingNames.GradingJobsQueue);

        return _channel;
    }

    public async Task PublishGradingJobAsync(GradingJobMessage message, CancellationToken cancellationToken = default)
    {
        var json = JsonSerializer.Serialize(message, JsonOptions);
        var body = Encoding.UTF8.GetBytes(json);

        var properties = new BasicProperties
        {
            MessageId = message.SubmissionId.ToString(),
            ContentType = "application/json",
            DeliveryMode = DeliveryModes.Persistent, // Persistent message (lưu đĩa)
            Timestamp = new AmqpTimestamp(message.SubmittedAt.ToUnixTimeSeconds())
        };

        await _syncLock.WaitAsync(cancellationToken);
        try
        {
            var channel = await EnsureChannelAsync(cancellationToken);

            // Default exchange ("") + routingKey = tên hàng đợi
            await channel.BasicPublishAsync(
                exchange: string.Empty,
                routingKey: MessagingNames.GradingJobsQueue,
                mandatory: false,
                basicProperties: properties,
                body: body,
                cancellationToken: cancellationToken);

            _logger.LogInformation(
                "[Producer] Da gui GradingJobMessage {SubmissionId} (SV: {StudentId}, Priority: {Priority}) vao hang doi '{Queue}'.",
                message.SubmissionId, message.StudentId, message.Priority, MessagingNames.GradingJobsQueue);
        }
        catch
        {
            // Nếu kết nối bị gián đoạn (vd: RabbitMQ bị tắt), dọn kết nối cũ để lần sau tự nối lại
            await DisposeCurrentAsync();
            throw;
        }
        finally
        {
            _syncLock.Release();
        }
    }

    private async Task DisposeCurrentAsync()
    {
        if (_channel is not null)
        {
            try { await _channel.DisposeAsync(); } catch { /* ignore */ }
            _channel = null;
        }
        if (_connection is not null)
        {
            try { await _connection.DisposeAsync(); } catch { /* ignore */ }
            _connection = null;
        }
    }

    public async ValueTask DisposeAsync()
    {
        await DisposeCurrentAsync();
        _syncLock.Dispose();
    }
}
