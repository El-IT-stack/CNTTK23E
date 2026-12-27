using Messaging.Contracts;
using System.Text;
using System.Text.Json;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddSingleton<IConnection>(_ =>
{
    var factory = new ConnectionFactory
    {
        HostName = builder.Configuration["RabbitMQ:HostName"] ?? "localhost",
        AutomaticRecoveryEnabled = true,
        NetworkRecoveryInterval = TimeSpan.FromSeconds(5)
    };
    return factory.CreateConnectionAsync("TaskProcessor").GetAwaiter().GetResult();
});
builder.Services.AddHostedService<QueueWorker>();
await builder.Build().RunAsync();

public sealed class QueueWorker(IConnection connection, IConfiguration configuration, ILogger<QueueWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);
        await channel.QueueDeclareAsync(QueueNames.TaskQueue, durable: true, exclusive: false, autoDelete: false, cancellationToken: stoppingToken);
        var prefetch = ushort.TryParse(configuration["Worker:PrefetchCount"], out var parsed) ? parsed : (ushort)1;
        await channel.BasicQosAsync(0, prefetch, false, stoppingToken);
        var name = configuration["Worker:Name"] ?? "W1";
        var delaySeconds = int.TryParse(configuration["Worker:DelaySeconds"], out var delay) ? Math.Max(0, delay) : 2;
        var done = 0;
        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, ea) =>
        {
            try
            {
                var message = JsonSerializer.Deserialize<TaskMessage>(Encoding.UTF8.GetString(ea.Body.Span));
                if (message is null) { await channel.BasicNackAsync(ea.DeliveryTag, false, false); return; }
                logger.LogInformation("[{Worker}] Nhan {TaskId} (uu tien {Priority}){Redelivered}", name, message.TaskId, message.Priority, ea.Redelivered ? " GIAO LAI" : "");
                await Task.Delay(TimeSpan.FromSeconds(message.Priority >= 3 ? Math.Min(delaySeconds, 1) : delaySeconds), stoppingToken);
                Interlocked.Increment(ref done);
                logger.LogInformation("[{Worker}] Xong {TaskId} -> ack. Tong da xu ly: {Done}", name, message.TaskId, done);
                await channel.BasicAckAsync(ea.DeliveryTag, false);
            }
            catch (JsonException ex) { logger.LogError(ex, "Thong diep hong -> nack requeue=false"); await channel.BasicNackAsync(ea.DeliveryTag, false, false); }
            catch (OperationCanceledException) { }
            catch (Exception ex) { logger.LogError(ex, "Loi tam thoi -> nack requeue=true"); await channel.BasicNackAsync(ea.DeliveryTag, false, true); }
        };
        await channel.BasicConsumeAsync(QueueNames.TaskQueue, autoAck: false, consumer, stoppingToken);
        logger.LogInformation("[{Worker}] Dang lang nghe {Queue} (prefetch={Prefetch})", name, QueueNames.TaskQueue, prefetch);
        await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
    }
}
