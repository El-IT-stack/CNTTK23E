using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
var host=Environment.GetEnvironmentVariable("RabbitMq__HostName")??"localhost";
var factory=new ConnectionFactory{HostName=host,ClientProvidedName=$"Grading.Worker-{StudentInfo.Mssv}"};
await using var connection=await factory.CreateConnectionAsync();
await using var channel=await connection.CreateChannelAsync();
await channel.QueueDeclareAsync(MessagingNames.GradingQueue,true,false,false);
await channel.ExchangeDeclareAsync(MessagingNames.SubmissionEventsExchange,ExchangeType.Topic,true,false);
var consumer=new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync+=async (_,ea)=>
{
    try {
        var job=JsonSerializer.Deserialize<GradingJobMessage>(Encoding.UTF8.GetString(ea.Body.Span));
        if(job is null){await channel.BasicNackAsync(ea.DeliveryTag,false,false);return;}
        await Task.Delay(TimeSpan.FromSeconds(2));
        var score=job.AnswerText.Trim().Length switch {>=80=>10,>=40=>8,>=12=>6,_=>3};
        var result=new SubmissionGradedEvent(job.SubmissionId,job.AssignmentId,job.StudentId,score,"Graded",DateTimeOffset.UtcNow);
        var body=Encoding.UTF8.GetBytes(JsonSerializer.Serialize(result));
        await channel.BasicPublishAsync(MessagingNames.SubmissionEventsExchange,MessagingNames.SubmissionGradedRoutingKey,false,
            new BasicProperties{ContentType="application/json",MessageId=job.SubmissionId.ToString(),Type=nameof(SubmissionGradedEvent),Persistent=true},body);
        Console.WriteLine($"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] Da cham submission {job.SubmissionId}: score={score}. Da phat event submission.graded.");
        await channel.BasicAckAsync(ea.DeliveryTag,false);
    } catch { await channel.BasicNackAsync(ea.DeliveryTag,false,true); throw; }
};
await channel.BasicConsumeAsync(MessagingNames.GradingQueue,false,consumer);
Console.WriteLine($"{StudentInfo.Tag} Grading.Worker dang nghe job va se phat event submission.graded.");
await Task.Delay(Timeout.InfiniteTimeSpan);


