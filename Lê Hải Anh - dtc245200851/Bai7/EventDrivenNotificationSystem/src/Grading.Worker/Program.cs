using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

using var stop=new CancellationTokenSource();
Console.CancelKeyPress+=(_,e)=>{e.Cancel=true;stop.Cancel();};
// PT3: GRADING_ROUTING_KEY=submission.grade, default is always the correct contract.
var routingKey=Environment.GetEnvironmentVariable("GRADING_ROUTING_KEY") ?? MessagingNames.SubmissionGradedRoutingKey;
var factory=new ConnectionFactory {HostName=Broker.Host,Port=Broker.Port,ClientProvidedName=$"Grading.Worker-{StudentInfo.Mssv}"};
await using var connection=await factory.CreateConnectionAsync();
await using var channel=await connection.CreateChannelAsync();
await using var publisher=await connection.CreateChannelAsync(new CreateChannelOptions(publisherConfirmationsEnabled:true,publisherConfirmationTrackingEnabled:true));
await channel.QueueDeclareAsync(MessagingNames.GradingQueue,true,false,false);
await publisher.ExchangeDeclareAsync(MessagingNames.SubmissionEventsExchange,ExchangeType.Topic,true,false);
await channel.BasicQosAsync(0,1,false);
Console.WriteLine($"{StudentInfo.Tag} Grading.Worker SAN SANG queue={MessagingNames.GradingQueue}, routingKey={routingKey}");
var consumer=new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync+=async(_,ea)=>
{
    try
    {
        var job=JsonSerializer.Deserialize<GradingJobMessage>(ea.Body.Span);
        if(job is null || string.IsNullOrWhiteSpace(job.AnswerText)){await channel.BasicNackAsync(ea.DeliveryTag,false,false);return;}
        Console.WriteLine($"{StudentInfo.Tag} Dang cham {job.SubmissionId}; redelivered={ea.Redelivered}");
        await Task.Delay(2000,stop.Token);
        var length=job.AnswerText.Trim().Length;
        var score=length>=80?10:length>=40?8:length>=12?6:3;
        var evt=new SubmissionGradedEvent(job.SubmissionId,job.AssignmentId,job.StudentId,score,"Graded",DateTimeOffset.UtcNow);
        await publisher.BasicPublishAsync(MessagingNames.SubmissionEventsExchange,routingKey,false,
            new BasicProperties {ContentType="application/json",Persistent=true,MessageId=job.SubmissionId.ToString(),Type=nameof(SubmissionGradedEvent)},
            JsonSerializer.SerializeToUtf8Bytes(evt),stop.Token);
        Console.WriteLine($"{StudentInfo.Tag} Da cham submission {job.SubmissionId}: score={score}. Da phat event {routingKey}.");
        await channel.BasicAckAsync(ea.DeliveryTag,false);
    }
    catch(JsonException ex) {Console.WriteLine($"{StudentInfo.Tag} JSON loi, NACK bo tin: {ex.Message}");await channel.BasicNackAsync(ea.DeliveryTag,false,false);}
    catch(OperationCanceledException) when(stop.IsCancellationRequested) { }
    catch(Exception ex) {Console.WriteLine($"{StudentInfo.Tag} Publish loi, NACK requeue=true: {ex.Message}");await channel.BasicNackAsync(ea.DeliveryTag,false,true);}
};
await channel.BasicConsumeAsync(MessagingNames.GradingQueue,false,consumer);
try {await Task.Delay(Timeout.Infinite,stop.Token);}catch(OperationCanceledException) { }
