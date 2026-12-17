using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

// BT4: Notification.Worker CO TINH nghe CUNG hang doi voi Grading.Worker
// de quan sat: mot hang doi nhieu consumer thi cac ben CHIA NHAU thong diep.
var hostName = Environment.GetEnvironmentVariable("RabbitMq__HostName") ?? "localhost";
var factory = new ConnectionFactory { HostName = hostName };

await using var connection = await factory.CreateConnectionAsync("Notification.Worker");
await using var channel = await connection.CreateChannelAsync();

await channel.QueueDeclareAsync(
    queue: MessagingNames.GradingQueue,
    durable: true,
    exclusive: false,
    autoDelete: false,
    arguments: null);

await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: 1, global: false);

var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (_, ea) =>
{
    var job = JsonSerializer.Deserialize<GradingJobMessage>(Encoding.UTF8.GetString(ea.Body.ToArray()));
    if (job is null)
    {
        await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
        return;
    }

    Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] [Notification] Ghi nhat ky: submission {job.SubmissionId} cua {job.StudentId}");
    await channel.BasicAckAsync(ea.DeliveryTag, multiple: false);
};

Console.WriteLine($"Notification.Worker lang nghe '{MessagingNames.GradingQueue}' (CUNG hang doi voi Grading.Worker). Nhan Enter de thoat.");
await channel.BasicConsumeAsync(queue: MessagingNames.GradingQueue, autoAck: false, consumer: consumer);

Console.ReadLine();
