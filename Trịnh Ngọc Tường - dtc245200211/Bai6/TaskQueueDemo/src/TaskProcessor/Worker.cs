using Messaging.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using System.Text.Json;

namespace TaskProcessor;

public class Worker(IConfiguration configuration)
    : BackgroundService
{
    private int completed = 0;
    private int nackCount = 0;

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        var hostName =
            configuration["RabbitMQ:HostName"] ?? "localhost";

        var port =
            configuration.GetValue<int>("RabbitMQ:Port", 5672);

        var queueName =
            configuration["RabbitMQ:QueueName"] ?? QueueNames.TaskQueue;

        var workerName =
            configuration["Worker:Name"] ?? "W1";

        var delaySeconds =
            configuration.GetValue<int>("Worker:DelaySeconds", 2);

        var prefetch =
            configuration.GetValue<ushort>("Worker:PrefetchCount", 1);

        var factory = new ConnectionFactory
        {
            HostName = hostName,
            Port = port,
            AutomaticRecoveryEnabled = true
        };

        await using var connection =
            await factory.CreateConnectionAsync(stoppingToken);

        await using var channel =
            await connection.CreateChannelAsync(
                cancellationToken: stoppingToken);

        await channel.QueueDeclareAsync(
            queue: queueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: stoppingToken
        );

        await channel.BasicQosAsync(
            prefetchSize: 0,
            prefetchCount: prefetch,
            global: false,
            cancellationToken: stoppingToken
        );

        var consumer = new AsyncEventingBasicConsumer(channel);

        consumer.ReceivedAsync += async (_, ea) =>
        {
            try
            {
                var message =
                    JsonSerializer.Deserialize<TaskMessage>(
                        ea.Body.Span);

                if (message is null)
                    throw new JsonException();

                Console.WriteLine(
                    $"[{workerName}] Nhan {message.TaskId} " +
                    $"(uu tien {message.Priority})"
                );

                var seconds = message.Priority == 3
                    ? 1
                    : delaySeconds;

                await Task.Delay(
                    TimeSpan.FromSeconds(seconds),
                    stoppingToken
                );

                await channel.BasicAckAsync(
                    ea.DeliveryTag,
                    multiple: false
                );

                completed++;

                Console.WriteLine(
                    $"[{workerName}] Da xu ly {message.TaskId}"
                );
            }
            catch (JsonException)
            {
                nackCount++;

                await channel.BasicNackAsync(
                    ea.DeliveryTag,
                    multiple: false,
                    requeue: false
                );

                Console.WriteLine("Thong diep khong hop le.");
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                // Dong ket noi de RabbitMQ giao lai viec chua ack.
            }
            catch (Exception ex)
            {
                nackCount++;

                Console.WriteLine($"Loi: {ex.Message}");

                await channel.BasicNackAsync(
                    ea.DeliveryTag,
                    multiple: false,
                    requeue: true
                );
            }
        };

        await channel.BasicConsumeAsync(
            queue: queueName,
            autoAck: false,
            consumer: consumer,
            cancellationToken: stoppingToken
        );

        Console.WriteLine(
            $"[{workerName}] Dang cho cong viec..."
        );

        try
        {
            await Task.Delay(
                Timeout.InfiniteTimeSpan,
                stoppingToken
            );
        }
        finally
        {
            Console.WriteLine(
                $"[{workerName}] Da xu ly: {completed}, " +
                $"Nack: {nackCount}"
            );
        }
    }
}