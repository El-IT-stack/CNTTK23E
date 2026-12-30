using System.Text;
using System.Text.Json;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

const string queueName = "workshop.materials";

var factory = new ConnectionFactory
{
    HostName = "localhost",
    AutomaticRecoveryEnabled = true
};

await using var connection = await factory.CreateConnectionAsync();
await using var channel = await connection.CreateChannelAsync();

await channel.QueueDeclareAsync(
    queue: queueName,
    durable: true,
    exclusive: false,
    autoDelete: false,
    arguments: null);

var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (_, eventArgs) =>
{
    var json = Encoding.UTF8.GetString(eventArgs.Body.Span);

    try
    {
        var slip = JsonSerializer.Deserialize<MaterialSlipMessage>(json);
        if (slip is null || string.IsNullOrWhiteSpace(slip.SlipCode))
        {
            throw new JsonException("Du lieu phieu khong hop le hoac rong.");
        }

        Console.WriteLine($"[NHAN PHIEU] Ma phieu: {slip.SlipCode} | Ma mat hang: {slip.ItemCode} | So luong: {slip.Quantity}");
        await channel.BasicAckAsync(eventArgs.DeliveryTag, multiple: false);
    }
    catch (JsonException ex)
    {
        Console.WriteLine($"[LOI JSON] Bo qua thong diep sai dinh dang: {ex.Message}");
        await channel.BasicNackAsync(eventArgs.DeliveryTag, multiple: false, requeue: false);
    }
};

await channel.BasicConsumeAsync(
    queue: queueName,
    autoAck: false,
    consumer: consumer);

Console.WriteLine($"Worker dang lang nghe hang doi '{queueName}'. Nhan Enter de thoat...");
Console.ReadLine();

public sealed record MaterialSlipMessage(string SlipCode, string ItemCode, int Quantity);