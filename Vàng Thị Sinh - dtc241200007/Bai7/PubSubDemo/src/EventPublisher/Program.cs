// Bước 3: kết nối RabbitMQ và khai báo topic exchange (chưa phát gì)
using EventContracts;
using RabbitMQ.Client;

var hostName = Environment.GetEnvironmentVariable("RabbitMQ__HostName") ?? "localhost";

var factory = new ConnectionFactory
{
    HostName = hostName,
    ClientProvidedName = $"EventPublisher-{StudentInfo.Mssv}"
};

await using var connection = await factory.CreateConnectionAsync();
await using var channel = await connection.CreateChannelAsync();

await channel.ExchangeDeclareAsync(
    exchange: EventNames.Exchange,
    type: ExchangeType.Topic,
    durable: true,
    autoDelete: false,
    arguments: null);

Console.WriteLine($"{StudentInfo.Tag} Da khai bao exchange {EventNames.Exchange} (topic). Nhan Enter de thoat...");
Console.ReadLine();
