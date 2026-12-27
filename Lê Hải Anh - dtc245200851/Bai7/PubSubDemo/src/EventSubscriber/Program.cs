using System.Collections.Concurrent;
using System.Text.Json;
using EventContracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

var pattern=args.FirstOrDefault() ?? "order.*";
// PT4 only: --no-dedup reproduces the commented-out block without editing the final source.
var dedup=!args.Contains("--no-dedup");
using var stop=new CancellationTokenSource();
Console.CancelKeyPress+=(_,e)=>{e.Cancel=true;stop.Cancel();};
var factory=new ConnectionFactory {HostName=Broker.Host,Port=Broker.Port,ClientProvidedName=$"EventSubscriber-{pattern}-{StudentInfo.Mssv}"};
await using var connection=await factory.CreateConnectionAsync();
await using var channel=await connection.CreateChannelAsync();
await channel.ExchangeDeclareAsync(EventNames.Exchange,ExchangeType.Topic,true,false);
var queue=$"demo.subscriber.{pattern.Replace("*","star").Replace("#","hash")}";
await channel.QueueDeclareAsync(queue,false,true,true);
await channel.QueueBindAsync(queue,EventNames.Exchange,pattern);
await channel.BasicQosAsync(0,1,false);
Console.WriteLine($"{StudentInfo.Tag} DANG NGHE pattern={pattern}, queue={queue}, dedup={dedup}");
var processedIds=new ConcurrentDictionary<string,byte>();
var consumer=new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync+=async(_,ea)=>
{
    DemoEvent? evt;
    try {evt=JsonSerializer.Deserialize<DemoEvent>(ea.Body.Span);}
    catch(JsonException ex) {Console.WriteLine($"{StudentInfo.Tag} JSON loi: {ex.Message}");await channel.BasicNackAsync(ea.DeliveryTag,false,false);return;}
    if(evt is null || string.IsNullOrWhiteSpace(evt.EventId)){await channel.BasicNackAsync(ea.DeliveryTag,false,false);return;}
    if(dedup && !processedIds.TryAdd(evt.EventId,0))
    {
        Console.WriteLine($"{StudentInfo.Tag} Bo qua trung lap: {evt.EventId}");
        await channel.BasicAckAsync(ea.DeliveryTag,false);return;
    }
    Console.WriteLine($"{StudentInfo.Tag} Nhan: {evt.EventId} [{ea.RoutingKey}] v{evt.Version} - {evt.Message}");
    await Task.Delay(500);
    await channel.BasicAckAsync(ea.DeliveryTag,false);
};
await channel.BasicConsumeAsync(queue,false,consumer);
try {await Task.Delay(Timeout.Infinite,stop.Token);} catch(OperationCanceledException) { }
