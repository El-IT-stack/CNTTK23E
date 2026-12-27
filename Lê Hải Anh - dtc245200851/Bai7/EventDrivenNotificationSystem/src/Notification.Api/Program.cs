using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using Microsoft.AspNetCore.SignalR;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

var builder=WebApplication.CreateBuilder(args);
builder.Services.AddSignalR();
builder.Services.AddSingleton<NotificationStore>();
builder.Services.AddHostedService<RabbitMqGradedEventSubscriber>();
var app=builder.Build();
app.MapGet("/",()=>Results.Ok(new {service="Notification.Api",student=StudentInfo.Mssv,status="running"}));
app.MapGet("/api/submissions/{submissionId:int}/notifications",(int submissionId,NotificationStore store)=>
    store.Get(submissionId) is {} item ? Results.Ok(item):Results.NotFound());
app.MapHub<SubmissionHub>("/hubs/submissions");
app.Run();
public static class SubmissionGroups {public static string ForSubmission(int id)=>$"submission:{id}";}
public sealed class SubmissionHub:Hub
{
    public async Task WatchSubmission(int submissionId)
    {
        if(submissionId<=0)throw new HubException("SubmissionId must be positive");
        await Groups.AddToGroupAsync(Context.ConnectionId,SubmissionGroups.ForSubmission(submissionId));
        Console.WriteLine($"{StudentInfo.Tag} Ket noi {Context.ConnectionId} theo doi submission:{submissionId}");
    }
}
public sealed class NotificationStore
{
    private readonly ConcurrentDictionary<int,SubmissionNotification> _items=new();
    public void Save(SubmissionNotification item)=>_items[item.SubmissionId]=item;
    public SubmissionNotification? Get(int id)=>_items.GetValueOrDefault(id);
}
public sealed class RabbitMqGradedEventSubscriber(IConfiguration configuration,NotificationStore store,
    IHubContext<SubmissionHub> hub,ILogger<RabbitMqGradedEventSubscriber> logger):BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var factory=new ConnectionFactory {HostName=configuration["RabbitMq:HostName"]??Broker.Host,
            Port=configuration.GetValue<int?>("RabbitMq:Port")??Broker.Port,ClientProvidedName=$"Notification.Api-{StudentInfo.Mssv}"};
        await using var connection=await factory.CreateConnectionAsync(ct);
        await using var channel=await connection.CreateChannelAsync(cancellationToken:ct);
        await channel.ExchangeDeclareAsync(MessagingNames.SubmissionEventsExchange,ExchangeType.Topic,true,false,cancellationToken:ct);
        await channel.QueueDeclareAsync(MessagingNames.NotificationQueue,true,false,false,cancellationToken:ct);
        await channel.QueueBindAsync(MessagingNames.NotificationQueue,MessagingNames.SubmissionEventsExchange,MessagingNames.SubmissionGradedRoutingKey,cancellationToken:ct);
        await channel.BasicQosAsync(0,1,false,ct);
        var path=configuration["Notifications:LogPath"]??Path.Combine(AppContext.BaseDirectory,"notifications.jsonl");
        var consumer=new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync+=async(_,ea)=>
        {
            try
            {
                var evt=JsonSerializer.Deserialize<SubmissionGradedEvent>(ea.Body.Span);
                if(evt is null){await channel.BasicNackAsync(ea.DeliveryTag,false,false,ct);return;}
                // BT3: write BEFORE saving/pushing/ACK. A file failure must not be ACKed.
                await File.AppendAllTextAsync(path,JsonSerializer.Serialize(evt)+Environment.NewLine,Encoding.UTF8,ct);
                var notification=new SubmissionNotification(evt.SubmissionId,evt.StudentId,evt.Score,evt.Status,evt.GradedAt);
                store.Save(notification);
                await hub.Clients.Group(SubmissionGroups.ForSubmission(evt.SubmissionId)).SendAsync("SubmissionGraded",notification,ct);
                logger.LogInformation("{Tag} Nhan event submission.graded: submission {Id} score={Score} -> da gui SignalR nhom submission:{Id}; JSONL OK",
                    StudentInfo.Tag,evt.SubmissionId,evt.Score,evt.SubmissionId);
                await channel.BasicAckAsync(ea.DeliveryTag,false,ct);
            }
            catch(OperationCanceledException) when(ct.IsCancellationRequested) { }
            catch(Exception ex)
            {
                logger.LogError("{Tag} {Error}: {Message}; NACK requeue=false",StudentInfo.Tag,ex.GetType().Name,ex.Message);
                await channel.BasicNackAsync(ea.DeliveryTag,false,false,ct);
            }
        };
        await channel.BasicConsumeAsync(MessagingNames.NotificationQueue,false,consumer,cancellationToken:ct);
        logger.LogInformation("{Tag} Notification.Api SAN SANG, queue ben={Queue}, JSONL={Path}",StudentInfo.Tag,MessagingNames.NotificationQueue,path);
        try{await Task.Delay(Timeout.Infinite,ct);}catch(OperationCanceledException) { }
    }
}
