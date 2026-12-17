using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Messaging.Contracts;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace TaskProcessor;

public sealed class QueueWorker(
    IConnection connection,
    IConfiguration configuration,
    ILogger<QueueWorker> logger) : BackgroundService
{
    private const int MaxTransientRetries = 3;
    private readonly string _workerName = configuration["Worker:Name"] ?? "W1";
    private readonly int _delaySeconds = Math.Max(0, int.TryParse(configuration["Worker:DelaySeconds"], out var configuredDelay) ? configuredDelay : 2);
    private readonly ushort _prefetchCount = (ushort)Math.Clamp(
        (int.TryParse(configuration["Worker:PrefetchCount"], out var configuredPrefetch) ? configuredPrefetch : 1), 1, ushort.MaxValue);
    private readonly ConcurrentDictionary<string, int> _retryCounts = new();
    private readonly ConcurrentDictionary<string, byte> _failedOnce = new();
    private readonly SemaphoreSlim _channelGate = new(1, 1);
    private long _completedCount;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);
        await channel.QueueDeclareAsync(QueueNames.TaskQueue, durable: true, exclusive: false,
            autoDelete: false, arguments: null, cancellationToken: stoppingToken);
        await channel.BasicQosAsync(0, _prefetchCount, global: false, cancellationToken: stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += (_, delivery) => HandleDeliveryAsync(channel, delivery, stoppingToken);
        var consumerTag = await channel.BasicConsumeAsync(QueueNames.TaskQueue, autoAck: false,
            consumer: consumer, cancellationToken: stoppingToken);

        logger.LogInformation("Worker {Worker} nghe {Queue}; prefetch={Prefetch}, delay={Delay}s, consumer={Tag}",
            _workerName, QueueNames.TaskQueue, _prefetchCount, _delaySeconds, consumerTag);

        try
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            logger.LogInformation("Worker {Worker} đang dừng; delivery chưa ACK sẽ được giao lại.", _workerName);
        }

        try
        {
            await channel.BasicCancelAsync(consumerTag, cancellationToken: CancellationToken.None);
        }
        catch (Exception exception)
        {
            logger.LogDebug(exception, "Không thể hủy consumer {Tag} khi đang dừng.", consumerTag);
        }
    }

    private async Task HandleDeliveryAsync(IChannel channel, BasicDeliverEventArgs delivery, CancellationToken stoppingToken)
    {
        var retryKey = delivery.BasicProperties.MessageId ?? Convert.ToHexString(SHA256.HashData(delivery.Body.Span));
        TaskMessage? message;
        try
        {
            var json = Encoding.UTF8.GetString(delivery.Body.Span);
            message = JsonSerializer.Deserialize<TaskMessage>(json);
            if (message is null || string.IsNullOrWhiteSpace(message.TaskId) || string.IsNullOrWhiteSpace(message.TaskName))
                throw new JsonException("TaskMessage thiếu TaskId hoặc TaskName.");
            retryKey = message.TaskId;
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException or ArgumentException)
        {
            logger.LogWarning(exception, "Worker {Worker}: message hỏng, NACK requeue=false; delivery={Tag}",
                _workerName, delivery.DeliveryTag);
            await TrySettleAsync(channel, delivery.DeliveryTag, ack: false, requeue: false, stoppingToken);
            return;
        }

        logger.LogInformation("Worker {Worker}: nhận {TaskId} | {TaskName} | priority={Priority}",
            _workerName, message.TaskId, message.TaskName, message.Priority);
        try
        {
            if (message.TaskName.StartsWith("TEMP-FAIL-ALWAYS", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Lỗi tạm thời mô phỏng lặp lại.");

            // Kịch bản lỗi có chủ ý: tên bắt đầu TEMP-FAIL-ONCE gây một lần lỗi rồi retry thành công.
            if (message.TaskName.StartsWith("TEMP-FAIL-ONCE", StringComparison.OrdinalIgnoreCase)
                && _failedOnce.TryAdd(retryKey, 0))
                throw new InvalidOperationException("Lỗi tạm thời mô phỏng (lần đầu).");

            await Task.Delay(TimeSpan.FromSeconds(_delaySeconds), stoppingToken);
            if (await TrySettleAsync(channel, delivery.DeliveryTag, ack: true, requeue: false, stoppingToken))
            {
                _retryCounts.TryRemove(retryKey, out _);
                _failedOnce.TryRemove(retryKey, out _);
                var completedCount = Interlocked.Increment(ref _completedCount);
                logger.LogInformation(
                    "Worker {Worker}: xử lý xong {TaskId} | priority={Priority}; ACK; tổng hoàn tất của worker={Count}",
                    _workerName, message.TaskId, message.Priority, completedCount);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            logger.LogInformation("Worker {Worker}: {TaskId} dừng trước ACK; broker có thể giao lại", _workerName, message.TaskId);
        }
        catch (Exception exception)
        {
            var retries = _retryCounts.AddOrUpdate(retryKey, 1, static (_, count) => count + 1);
            var requeue = retries <= MaxTransientRetries;
            logger.LogError(exception, "Worker {Worker}: lỗi {TaskId}; retry {Retry}/{Max}; NACK requeue={Requeue}",
                _workerName, message.TaskId, retries, MaxTransientRetries, requeue);
            await TrySettleAsync(channel, delivery.DeliveryTag, ack: false, requeue, stoppingToken);
        }
    }

    private async Task<bool> TrySettleAsync(IChannel channel, ulong deliveryTag, bool ack, bool requeue, CancellationToken token)
    {
        try
        {
            await _channelGate.WaitAsync(token);
            try
            {
                if (ack)
                    await channel.BasicAckAsync(deliveryTag, multiple: false, token);
                else
                    await channel.BasicNackAsync(deliveryTag, multiple: false, requeue, token);
            }
            finally
            {
                _channelGate.Release();
            }
            if (!ack)
                logger.LogWarning("Worker {Worker}: NACK delivery={Tag}, requeue={Requeue}", _workerName, deliveryTag, requeue);
            return true;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // Channel đóng khi host dừng: broker sẽ giao lại delivery chưa ACK.
            return false;
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Worker {Worker}: settle delivery={Tag} thất bại; channel đóng sẽ khiến broker giao lại",
                _workerName, deliveryTag);
            return false;
        }
    }
}

