using System.Text.Json;
using EventContracts;
using RabbitMQ.Client;

var mode=args.FirstOrDefault() ?? "all";
if(args.Length>1 && (!int.TryParse(args[1],out var n) || n<1 || n>1000))
    throw new ArgumentException("Count must be 1..1000");
var count=args.Length>1 ? int.Parse(args[1]):1;
var factory=new ConnectionFactory {HostName=Broker.Host,Port=Broker.Port,ClientProvidedName=$"EventPublisher-{StudentInfo.Mssv}"};
await using var connection=await factory.CreateConnectionAsync();
await using var channel=await connection.CreateChannelAsync(new CreateChannelOptions(publisherConfirmationsEnabled:true,publisherConfirmationTrackingEnabled:true));
await channel.ExchangeDeclareAsync(EventNames.Exchange,ExchangeType.Topic,durable:true,autoDelete:false);
Console.WriteLine($"{StudentInfo.Tag} Exchange={EventNames.Exchange} topic; broker={Broker.Host}:{Broker.Port}");
string NextId()=>$"EVT-{StudentInfo.Last4}-{Guid.NewGuid():N}"[..15];
switch(mode)
{
    case "declare": Console.WriteLine($"{StudentInfo.Tag} Da khai bao exchange (chua phat)"); break;
    case "all": foreach(var key in RoutingKeys.All) await Publish(key,NextId(),$"Su kien {key}");break;
    case "dup":
        var id=NextId();
        await Publish(RoutingKeys.OrderPaid,id,"Thanh toan don hang (lan 1)");
        await Publish(RoutingKeys.OrderPaid,id,"Thanh toan don hang (lan 2 - TRUNG)");break;
    case "v2":
        var eventId=NextId();
        await Send(RoutingKeys.OrderCreated,eventId,new {EventId=eventId,EventType=RoutingKeys.OrderCreated,
            Message="Don hang moi (phien ban 2.0, co Priority)",Version="2.0",Timestamp=DateTimeOffset.UtcNow,Priority="High"});break;
    default: for(var i=0;i<count;i++) await Publish(mode,NextId(),$"Su kien {mode} #{i+1}");break;
}
Console.WriteLine($"{StudentInfo.Tag} Xong. Publisher khong biet ai da nhan.");
async Task Publish(string key,string id,string message)=>await Send(key,id,new DemoEvent(id,key,message,"1.0",DateTimeOffset.UtcNow));
async Task Send<T>(string key,string id,T evt)
{
    var bytes=JsonSerializer.SerializeToUtf8Bytes(evt);
    await channel.BasicPublishAsync(EventNames.Exchange,key,mandatory:false,
        basicProperties:new BasicProperties {ContentType="application/json",MessageId=id,Type=key,Persistent=true},body:bytes);
    Console.WriteLine($"{StudentInfo.Tag} Da phat {id} key={key} ({bytes.Length} byte)");
}
