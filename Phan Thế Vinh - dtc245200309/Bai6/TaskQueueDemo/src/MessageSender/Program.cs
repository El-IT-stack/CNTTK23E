using System.Text.Json;
using Messaging.Contracts;
using Microsoft.Extensions.Configuration;
using RabbitMQ.Client;

var config = new ConfigurationBuilder()
    .SetBasePath(AppContext.BaseDirectory)
    .AddJsonFile("appsettings.json", optional: true)
    .AddEnvironmentVariables()
    .Build();

var settings = RabbitMqSettings.FromValues(
    config["RabbitMq:HostName"],
    config["RabbitMq:Port"],
    config["RabbitMq:VirtualHost"],
    config["RabbitMq:UserName"],
    config["RabbitMq:Password"],
    config["RabbitMq:QueueName"]);

int count = args.Length > 0 && int.TryParse(args[0], out var parsed) && parsed > 0 ? parsed : 5;

var factory = new ConnectionFactory
{
    HostName = settings.HostName,
    Port = settings.Port,
    VirtualHost = settings.VirtualHost,
    UserName = settings.UserName,
    Password = settings.Password
};

await using var connection = await factory.CreateConnectionAsync();
var channelOptions = new CreateChannelOptions(
    publisherConfirmationsEnabled: true,
    publisherConfirmationTrackingEnabled: true);
await using var channel = await connection.CreateChannelAsync(channelOptions);

await channel.QueueDeclareAsync(
    queue: settings.QueueName,
    durable: true,
    exclusive: false,
    autoDelete: false);

Console.WriteLine($"[MessageSender] Connected to {settings.HostName}:{settings.Port}. Sending {count} tasks to '{settings.QueueName}'...");

for (int i = 1; i <= count; i++)
{
    var message = new TaskMessage(
        TaskId: Guid.NewGuid(),
        Title: $"Demo Task #{i}",
        DurationMs: 1000,
        CreatedAtUtc: DateTimeOffset.UtcNow);

    var body = JsonSerializer.SerializeToUtf8Bytes(message);
    var props = new BasicProperties
    {
        Persistent = true,
        ContentType = "application/json",
        MessageId = message.TaskId.ToString()
    };

    await channel.BasicPublishAsync(
        exchange: string.Empty,
        routingKey: settings.QueueName,
        mandatory: true,
        basicProperties: props,
        body: body);

    Console.WriteLine($"[MessageSender] Sent & Confirmed: {message.Title} ({message.TaskId})");
}

Console.WriteLine("[MessageSender] Done.");
