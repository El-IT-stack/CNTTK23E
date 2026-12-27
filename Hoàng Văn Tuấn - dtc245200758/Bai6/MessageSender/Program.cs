using System.Text.Json;
using Microsoft.Extensions.Hosting;
using RabbitMQ.Client;
using TaskQueueDemo.Contracts;

var builder = Host.CreateApplicationBuilder(Array.Empty<string>());

var queueName = builder.Configuration["RabbitMq:QueueName"] ?? "task_queue";
var connectionFactory = new ConnectionFactory
{
    Uri = new Uri(builder.Configuration["RabbitMq:Uri"] ?? "amqp://guest:guest@localhost:5672/"),
    AutomaticRecoveryEnabled = true
};

await using var connection = await connectionFactory.CreateConnectionAsync(
    "TaskQueueDemo.Sender");
await using var channel = await connection.CreateChannelAsync(
    new CreateChannelOptions(
        publisherConfirmationsEnabled: true,
        publisherConfirmationTrackingEnabled: true));
await QueueSetup.DeclareAsync(channel, queueName);

var text = args.Length > 0
    ? string.Join(' ', args)
    : "Bai 6 task...";
var workItem = new WorkItem(Guid.NewGuid(), text, DateTimeOffset.UtcNow);
var properties = new BasicProperties
{
    Persistent = true,
    ContentType = "application/json"
};
var body = JsonSerializer.SerializeToUtf8Bytes(workItem);

await channel.BasicPublishAsync(
    exchange: string.Empty,
    routingKey: queueName,
    mandatory: true,
    basicProperties: properties,
    body: body);

Console.WriteLine($"Queued {workItem.Id}: {workItem.Text}");

static class QueueSetup
{
    public static async Task DeclareAsync(IChannel channel, string queueName)
    {
        var deadLetterQueue = $"{queueName}.dead";
        await channel.QueueDeclareAsync(
            queue: deadLetterQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null);
        await channel.QueueDeclareAsync(
            queue: queueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: new Dictionary<string, object?>
            {
                ["x-dead-letter-exchange"] = string.Empty,
                ["x-dead-letter-routing-key"] = deadLetterQueue
            });
    }
}
