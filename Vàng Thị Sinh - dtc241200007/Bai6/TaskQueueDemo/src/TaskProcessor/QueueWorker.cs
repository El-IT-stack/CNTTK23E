using System.Text;
using System.Text.Json;
using Messaging.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace TaskProcessor;

public sealed class QueueWorker(
    IConnection connection,
    IConfiguration configuration,
    ILogger<QueueWorker> logger) : BackgroundService
{
    private readonly string _name = configuration["Worker:Name"] ?? "W1";
    private readonly int _delaySeconds = configuration.GetValue("Worker:DelaySeconds", 2);
    private readonly ushort _prefetchCount = configuration.GetValue<ushort>("Worker:PrefetchCount", 1);

    private int _done;
    private int _nacks;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // (1) Mở channel từ connection singleton
        await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);

        // (2) Khai báo hàng đợi bền vững cùng tham số với producer
        await channel.QueueDeclareAsync(
            queue: QueueNames.TaskQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: stoppingToken);

        // Prefetch (QoS): mỗi worker chỉ cầm tối đa PrefetchCount thông điệp chưa ack
        await channel.BasicQosAsync(
            prefetchSize: 0,
            prefetchCount: _prefetchCount,
            global: false,
            cancellationToken: stoppingToken);

        // (3) Đăng ký consumer theo kiểu notify (RabbitMQ đẩy thông điệp tới)
        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, ea) =>
        {
            var json = Encoding.UTF8.GetString(ea.Body.Span);
            TaskMessage? task;

            try
            {
                task = JsonSerializer.Deserialize<TaskMessage>(json);
            }
            catch (JsonException)
            {
                task = null;
            }

            // Trường hợp 3 (hỏng): không đọc được JSON hoặc null -> nack, requeue: false
            if (task is null)
            {
                Interlocked.Increment(ref _nacks);
                logger.LogWarning(
                    "[{W}] Thong diep hong, tu choi (nack, requeue=false): {Raw}",
                    _name, json);
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
                return;
            }

            // Trường hợp 2 (lỗi tạm): mô phỏng lỗi tạm ở lần giao đầu tiên cho việc có tên chứa "tam-thoi"
            if (task.TaskName.Contains("tam-thoi", StringComparison.OrdinalIgnoreCase) && !ea.Redelivered)
            {
                Interlocked.Increment(ref _nacks);
                logger.LogWarning(
                    "[{W}] {Id} loi tam thoi -> nack, requeue=true (tra lai hang doi)",
                    _name, task.TaskId);
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: true);
                return;
            }

            try
            {
                // Luyện tập PI 6.2: mức ưu tiên 3 xử lý 1 giây thay vì DelaySeconds (2 giây)
                var delay = task.Priority >= 3 ? 1 : _delaySeconds;
                var redelivered = ea.Redelivered ? " (GIAO LAI)" : string.Empty;

                logger.LogInformation(
                    "[{W}] Nhan {Id}: {Name} (uu tien {P}){Redelivered} -> dang xu ly {Delay}s...",
                    _name, task.TaskId, task.TaskName, task.Priority, redelivered, delay);

                await Task.Delay(TimeSpan.FromSeconds(delay), stoppingToken);

                // Trường hợp 1 (xong): xử lý xong mới gọi BasicAckAsync
                await channel.BasicAckAsync(ea.DeliveryTag, multiple: false, cancellationToken: stoppingToken);
                var done = Interlocked.Increment(ref _done);

                logger.LogInformation(
                    "[{W}] Xong {Id} -> ack. Tong da xu ly: {Done}",
                    _name, task.TaskId, done);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning(
                    "[{W}] Bi dung giua chung khi dang xu ly {Id} (chua ack, RabbitMQ se giao lai).",
                    _name, task.TaskId);
            }
            catch (Exception ex)
            {
                // Lỗi tạm bất ngờ -> trả lại hàng đợi để thử lại
                Interlocked.Increment(ref _nacks);
                logger.LogError(
                    ex,
                    "[{W}] Loi tam thoi khi xu ly {Id} -> nack, requeue=true",
                    _name, task.TaskId);
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: true);
            }
        };

        // (4) Bắt đầu tiêu thụ với autoAck: false
        await channel.BasicConsumeAsync(
            queue: QueueNames.TaskQueue,
            autoAck: false,
            consumer: consumer,
            cancellationToken: stoppingToken);

        logger.LogInformation(
            "[{W}] Dang lang nghe hang doi '{Queue}' (prefetch={Prefetch}, delay={Delay}s). Nhan Ctrl+C de dung.",
            _name, QueueNames.TaskQueue, _prefetchCount, _delaySeconds);

        // (5) Chờ đến khi Host dừng (Ctrl+C)
        try
        {
            await Task.Delay(Timeout.Infinite, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            // Thoát êm khi Host hủy stoppingToken
        }
        finally
        {
            logger.LogInformation(
                "[{W}] Dung worker: {Done} viec xong, {Nack} lan nack",
                _name, _done, _nacks);
        }
    }
}
