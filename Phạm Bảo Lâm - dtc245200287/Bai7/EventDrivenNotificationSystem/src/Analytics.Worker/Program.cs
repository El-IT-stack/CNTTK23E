using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

var factory = new ConnectionFactory
{
    HostName = Environment.GetEnvironmentVariable("RabbitMQ__HostName")
        ?? "localhost",
    UserName = Environment.GetEnvironmentVariable("RabbitMQ__UserName")
        ?? "guest",
    Password = Environment.GetEnvironmentVariable("RabbitMQ__Password")
        ?? "guest",
    ClientProvidedName = $"Analytics.Worker-{StudentInfo.Mssv}"
};

await using var connection = await factory.CreateConnectionAsync();
await using var channel = await connection.CreateChannelAsync();

await channel.ExchangeDeclareAsync(
    exchange: MessagingNames.SubmissionEventsExchange,
    type: ExchangeType.Topic,
    durable: true,
    autoDelete: false
);

await channel.QueueDeclareAsync(
    queue: MessagingNames.AnalyticsQueue,
    durable: true,
    exclusive: false,
    autoDelete: false
);

await channel.QueueBindAsync(
    queue: MessagingNames.AnalyticsQueue,
    exchange: MessagingNames.SubmissionEventsExchange,
    routingKey: MessagingNames.SubmissionReceivedRoutingKey
);

await channel.QueueBindAsync(
    queue: MessagingNames.AnalyticsQueue,
    exchange: MessagingNames.SubmissionEventsExchange,
    routingKey: MessagingNames.SubmissionGradedRoutingKey
);

int receivedCount = 0;
int gradedCount = 0;

var consumer = new AsyncEventingBasicConsumer(channel);

consumer.ReceivedAsync += async (_, eventArgs) =>
{
    var json = Encoding.UTF8.GetString(eventArgs.Body.ToArray());

    try
    {
        using var document = JsonDocument.Parse(json);
    }
    catch (JsonException)
    {
        await channel.BasicNackAsync(
            eventArgs.DeliveryTag,
            multiple: false,
            requeue: false
        );
        return;
    }

    switch (eventArgs.RoutingKey)
    {
        case "submission.received":
            receivedCount++;
            break;

        case "submission.graded":
            gradedCount++;
            break;
    }

    Console.WriteLine(
        $"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] " +
        $"{eventArgs.RoutingKey} {json}"
    );

    Console.WriteLine(
        $"{StudentInfo.Tag} Thong ke: da nhan {receivedCount} bai, " +
        $"da cham {gradedCount} bai"
    );

    await channel.BasicAckAsync(
        eventArgs.DeliveryTag,
        multiple: false
    );
};

await channel.BasicConsumeAsync(
    queue: MessagingNames.AnalyticsQueue,
    autoAck: false,
    consumer: consumer
);

Console.WriteLine(
    $"{StudentInfo.Tag} Analytics.Worker dang nghe " +
    "submission.received + submission.graded"
);

await Task.Delay(Timeout.InfiniteTimeSpan);
