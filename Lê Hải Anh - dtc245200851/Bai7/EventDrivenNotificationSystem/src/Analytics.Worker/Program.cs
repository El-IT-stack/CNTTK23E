using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

using var stop=new CancellationTokenSource();
Console.CancelKeyPress+=(_,e)=>{e.Cancel=true;stop.Cancel();};
var factory=new ConnectionFactory {HostName=Broker.Host,Port=Broker.Port,ClientProvidedName=$"Analytics.Worker-{StudentInfo.Mssv}"};
await using var connection=await factory.CreateConnectionAsync();
await using var channel=await connection.CreateChannelAsync();
await channel.ExchangeDeclareAsync(MessagingNames.SubmissionEventsExchange,ExchangeType.Topic,true,false);
await channel.QueueDeclareAsync(MessagingNames.AnalyticsQueue,true,false,false);
foreach(var key in new[]{MessagingNames.SubmissionReceivedRoutingKey,MessagingNames.SubmissionGradedRoutingKey})
    await channel.QueueBindAsync(MessagingNames.AnalyticsQueue,MessagingNames.SubmissionEventsExchange,key);
await channel.BasicQosAsync(0,1,false);
var received=new HashSet<int>();var graded=new HashSet<int>();
Console.WriteLine($"{StudentInfo.Tag} Analytics.Worker DANG NGHE submission.received + submission.graded");
var consumer=new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync+=async(_,ea)=>
{
    try
    {
        var json=Encoding.UTF8.GetString(ea.Body.Span);
        using var document=JsonDocument.Parse(json);
        var id=document.RootElement.GetProperty("SubmissionId").GetInt32();
        if(ea.RoutingKey==MessagingNames.SubmissionReceivedRoutingKey)received.Add(id);
        if(ea.RoutingKey==MessagingNames.SubmissionGradedRoutingKey)graded.Add(id);
        Console.WriteLine($"{StudentInfo.Tag} {ea.RoutingKey} {json}");
        Console.WriteLine($"{StudentInfo.Tag} Thong ke: da nhan {received.Count} bai, da cham {graded.Count} bai");
        await channel.BasicAckAsync(ea.DeliveryTag,false);
    }
    catch(Exception ex){Console.WriteLine($"{StudentInfo.Tag} NACK: {ex.Message}");await channel.BasicNackAsync(ea.DeliveryTag,false,false);}
};
await channel.BasicConsumeAsync(MessagingNames.AnalyticsQueue,false,consumer);
try{await Task.Delay(Timeout.Infinite,stop.Token);}catch(OperationCanceledException) { }
