using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

// BT4 (Mo rong): Minh hoa loi khi gan them Notification.Worker vao CUNG hang doi edusubmit.grading.jobs.
// Do RabbitMQ chia tin nhan theo mo hinh Competing Consumers (1 tin nhan -> 1 consumer),
// Notification.Worker se "gianh mat" mot nua so bai nop cua Grading.Worker!
// Giai phap dung (Bai 7): dung Fanout Exchange phat ban sao sang 2 hang doi rieng:
//   - edusubmit.grading.jobs       -> Grading.Worker
//   - edusubmit.notification.jobs  -> Notification.Worker

var hostName = Environment.GetEnvironmentVariable("RabbitMq__HostName") ?? "localhost";
var workerName = Environment.GetEnvironmentVariable("WORKER_NAME") ?? "Notify-1";

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cts.Cancel();
};

var factory = new ConnectionFactory
{
    HostName = hostName,
    AutomaticRecoveryEnabled = true
};

await using var connection = await factory.CreateConnectionAsync(cts.Token);
await using var channel = await connection.CreateChannelAsync(cancellationToken: cts.Token);

await channel.QueueDeclareAsync(
    queue: MessagingNames.GradingQueue,
    durable: true,
    exclusive: false,
    autoDelete: false,
    arguments: null,
    cancellationToken: cts.Token);

await channel.BasicQosAsync(0, 1, false, cts.Token);

var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (_, ea) =>
{
    var json = Encoding.UTF8.GetString(ea.Body.ToArray());
    var job = JsonSerializer.Deserialize<GradingJobMessage>(json);

    if (job is not null)
    {
        Console.WriteLine(
            $"[{workerName}] [BT4-DEMO] Gui thong bao 'Da nhan bai #{job.SubmissionId}' cho sv={job.StudentId} " +
            $"(LUU Y: vi dung chung hang doi, Grading.Worker KHONG nhan duoc bai nay!).");
    }

    await channel.BasicAckAsync(ea.DeliveryTag, multiple: false);
};

await channel.BasicConsumeAsync(
    queue: MessagingNames.GradingQueue,
    autoAck: false,
    consumer: consumer,
    cancellationToken: cts.Token);

Console.WriteLine($"[{workerName}] [BT4-DEMO] Dang nghe chung hang doi '{MessagingNames.GradingQueue}'. Nhan Ctrl+C de dung.");

try
{
    await Task.Delay(Timeout.Infinite, cts.Token);
}
catch (OperationCanceledException)
{
    // Dung worker
}
