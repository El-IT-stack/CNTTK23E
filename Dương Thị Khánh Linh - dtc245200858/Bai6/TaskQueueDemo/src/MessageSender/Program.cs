using System.Text;
using System.Text.Json;
using Messaging.Contracts;
using RabbitMQ.Client;
var factory = new ConnectionFactory { HostName = Environment.GetEnvironmentVariable("RabbitMQ__HostName") ?? "localhost" };
await using var connection = await factory.CreateConnectionAsync();
await using var channel = await connection.CreateChannelAsync();
await channel.QueueDeclareAsync(QueueNames.TaskQueue, durable:true, exclusive:false, autoDelete:false, arguments:null);
var kind = args.FirstOrDefault() ?? "normal";
var priority = int.TryParse(args.Skip(1).FirstOrDefault(), out var p) && p is >=1 and <=3 ? p : 1;
var count = kind is "tam-thoi" or "hong" ? 1 : 5;
for (var i=1;i<=count;i++) {
 var id=Guid.NewGuid().ToString("N");
 var body=kind=="hong" ? Encoding.UTF8.GetBytes("{invalid-json") : JsonSerializer.SerializeToUtf8Bytes(new TaskMessage(id, kind=="tam-thoi" ? "tam-thoi" : $"Cong viec {i}",priority,DateTimeOffset.UtcNow));
 await channel.BasicPublishAsync(string.Empty,QueueNames.TaskQueue,false,new BasicProperties { ContentType="application/json", MessageId=id, Persistent=true },body);
 Console.WriteLine($"Da gui {id}: {kind}, priority={priority}");
}

