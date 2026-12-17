using System.Text;
using System.Text.Json;
using Messaging.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace TaskProcessor;

public sealed class QueueWorker : BackgroundService
{
    private readonly IConnection _connection;
    private readonly ILogger<QueueWorker> _logger;
    private readonly string _workerName;
    private readonly int _delaySeconds;
    private readonly ushort _prefetchCount;
    private readonly string _queueName;
    private readonly bool _durable;
    private readonly bool _autoAck;
    private readonly int _runSeconds;
    private readonly IHostApplicationLifetime _lifetime;

    private IChannel? _channel;
    private int _done;
    private int _nacks;

    public QueueWorker(
        IConnection connection,
        IConfiguration config,
        ILogger<QueueWorker> logger,
        IHostApplicationLifetime lifetime)
    {
        _connection = connection;
        _logger = logger;
        _lifetime = lifetime;
        _workerName = config["Worker:Name"] ?? "W1";
        _delaySeconds = config.GetValue("Worker:DelaySeconds", 2);
        _prefetchCount = (ushort)config.GetValue("Worker:PrefetchCount", 1);
        _queueName = config["Worker:QueueName"] ?? QueueNames.TaskQueue;
        _durable = config.GetValue("Worker:Durable", true);
        _autoAck = config.GetValue("Worker:AutoAck", false);
        _runSeconds = config.GetValue("Worker:RunSeconds", 0);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _channel = await _connection.CreateChannelAsync(cancellationToken: stoppingToken);

        await _channel.QueueDeclareAsync(
            queue: _queueName,
            durable: _durable,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: stoppingToken);

        await _channel.BasicQosAsync(
            prefetchSize: 0,
            prefetchCount: _prefetchCount,
            global: false,
            cancellationToken: stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(_channel);
        consumer.ReceivedAsync += async (_, ea) =>
        {
            var rawJson = Encoding.UTF8.GetString(ea.Body.ToArray());
            TaskMessage? task;

            try
            {
                task = JsonSerializer.Deserialize<TaskMessage>(rawJson);
                if (task is null || string.IsNullOrWhiteSpace(task.TaskId))
                {
                    throw new JsonException("TaskMessage rong hoac thieu TaskId.");
                }
            }
            catch (JsonException)
            {
                Interlocked.Increment(ref _nacks);
                _logger.LogWarning(
                    "[{Worker}] Thong diep hong, tu choi (nack, requeue=false): {Raw}",
                    _workerName,
                    rawJson);

                if (!_autoAck)
                {
                    await _channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
                }
                return;
            }

            if (task.TaskName.Contains("tam-thoi", StringComparison.OrdinalIgnoreCase) && !ea.Redelivered)
            {
                Interlocked.Increment(ref _nacks);
                _logger.LogWarning(
                    "[{Worker}] {TaskId} loi tam thoi -> nack, requeue=true (tra lai hang doi)",
                    _workerName,
                    task.TaskId);

                if (!_autoAck)
                {
                    await _channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: true);
                }
                return;
            }

            var delaySeconds = task.Priority >= 3 ? 1 : _delaySeconds;
            var redeliveredNote = ea.Redelivered ? " [GIAO LAI]" : string.Empty;

            _logger.LogInformation(
                "[{Worker}] Nhan {TaskId}: {TaskName} (uu tien {Priority}){Redelivered} -> dang xu ly {Delay}s...",
                _workerName,
                task.TaskId,
                task.TaskName,
                task.Priority,
                redeliveredNote,
                delaySeconds);

            await Task.Delay(TimeSpan.FromSeconds(delaySeconds), stoppingToken);

            var doneCount = Interlocked.Increment(ref _done);
            if (!_autoAck)
            {
                await _channel.BasicAckAsync(ea.DeliveryTag, multiple: false);
            }

            _logger.LogInformation(
                "[{Worker}] Xong {TaskId} -> ack. Tong da xu ly: {Done}",
                _workerName,
                task.TaskId,
                doneCount);
        };

        await _channel.BasicConsumeAsync(
            queue: _queueName,
            autoAck: _autoAck,
            consumer: consumer,
            cancellationToken: stoppingToken);

        _logger.LogInformation(
            "[{Worker}] Dang lang nghe hang doi '{Queue}' (prefetch={Prefetch}, delay={Delay}s, autoAck={AutoAck})...",
            _workerName,
            _queueName,
            _prefetchCount,
            _delaySeconds,
            _autoAck);

        try
        {
            if (_runSeconds > 0)
            {
                await Task.Delay(TimeSpan.FromSeconds(_runSeconds), stoppingToken);
                _lifetime.StopApplication();
            }
            else
            {
                await Task.Delay(Timeout.Infinite, stoppingToken);
            }
        }
        catch (OperationCanceledException)
        {
            // Normal graceful shutdown
        }
        finally
        {
            _logger.LogInformation(
                "[{Worker}] Dung worker: {Done} viec xong, {Nacks} lan nack",
                _workerName,
                _done,
                _nacks);
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        if (_channel is not null)
        {
            await _channel.CloseAsync(cancellationToken);
            await _channel.DisposeAsync();
        }
    }
}
