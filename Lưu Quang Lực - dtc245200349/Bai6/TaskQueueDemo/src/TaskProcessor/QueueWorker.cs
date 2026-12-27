using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Configuration;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using Messaging.Contracts;
using System.Text.Json;

sealed class QueueWorker(IConfiguration config) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        var factory = new ConnectionFactory {
            HostName = config["RabbitMQ:HostName"] ?? "localhost",
            Port = config.GetValue("RabbitMQ:Port", 25673)
        };
        var name = config["Worker:Name"] ?? "W1";
        var delay = TimeSpan.FromSeconds(config.GetValue("Worker:DelaySeconds", 2));
        await using var connection = await factory.CreateConnectionAsync(stop);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: stop);
        var queue = config["Worker:Queue"] ?? QueueNames.TaskQueue;
        await channel.QueueDeclareAsync(queue, durable: config.GetValue("Worker:Durable", true), exclusive: false, autoDelete: false);
        var prefetch = config.GetValue<ushort>("Worker:PrefetchCount", 1);
        if (prefetch == 0) throw new InvalidOperationException("Worker:PrefetchCount must be positive.");
        await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: prefetch, global: false);
        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, e) =>
        {
            TaskMessage? task;
            try { task = JsonSerializer.Deserialize<TaskMessage>(e.Body.Span); }
            catch (JsonException) { task = null; }
            if (task is null || string.IsNullOrWhiteSpace(task.TaskName) || string.IsNullOrWhiteSpace(task.TaskId))
            {
                Console.WriteLine($"[{name}] JSON hong -> nack requeue=false");
                await channel.BasicNackAsync(e.DeliveryTag, multiple: false, requeue: false);
                return;
            }
            Console.WriteLine($"[{name}] Nhan {task.TaskId} {task.TaskName} {(e.Redelivered ? "GIAO LAI" : "")}");
            if (task.TaskName.StartsWith("tam-thoi") && !e.Redelivered)
            {
                Console.WriteLine($"[{name}] Loi tam -> nack requeue=true");
                await channel.BasicNackAsync(e.DeliveryTag, multiple: false, requeue: true);
                return;
            }
            try { await Task.Delay(delay, stop); }
            catch (OperationCanceledException) { return; }
            await channel.BasicAckAsync(e.DeliveryTag, multiple: false);
            Console.WriteLine($"[{name}] Xong {task.TaskId} -> ack");
        };
        await channel.BasicConsumeAsync(queue, autoAck: false, consumer: consumer);
        Console.WriteLine($"[{name}] Listening {queue}");
        await Task.Delay(Timeout.Infinite, stop);
    }
}
