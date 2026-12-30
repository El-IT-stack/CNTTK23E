using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using Microsoft.AspNetCore.SignalR;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
var builder=WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls("http://localhost:5300");
builder.Services.AddSignalR(); builder.Services.AddSingleton<NotificationStore>(); builder.Services.AddHostedService<GradedSubscriber>();
var app=builder.Build();
app.MapGet("/",()=>Results.Ok(new{service="Notification.Api",student=StudentInfo.Mssv,status="running"}));
app.MapGet("/api/submissions/{id:int}/notifications",(int id,NotificationStore store)=>store.Get(id) is {} item?Results.Ok(item):Results.NotFound());
app.MapHub<SubmissionHub>("/hubs/submissions"); app.Run();
public sealed class SubmissionHub:Hub
{
    public Task WatchSubmission(int submissionId)=>Groups.AddToGroupAsync(Context.ConnectionId,$"submission:{submissionId}");
}
public sealed class NotificationStore
{
    private readonly ConcurrentDictionary<int,SubmissionNotification> items=new();
    public void Save(SubmissionGradedEvent e)=>items[e.SubmissionId]=new(e.SubmissionId,e.StudentId,e.Score,e.Status,e.GradedAt);
    public SubmissionNotification? Get(int id)=>items.GetValueOrDefault(id);
}
public sealed class GradedSubscriber(IConfiguration config,NotificationStore store,IHubContext<SubmissionHub> hub,ILogger<GradedSubscriber> logger):BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var factory=new ConnectionFactory{HostName=config["RabbitMq:HostName"]??"localhost",ClientProvidedName=$"Notification.Api-{StudentInfo.Mssv}"};
        await using var connection=await factory.CreateConnectionAsync(stoppingToken); await using var channel=await connection.CreateChannelAsync(cancellationToken:stoppingToken);
        await channel.ExchangeDeclareAsync(MessagingNames.SubmissionEventsExchange,ExchangeType.Topic,true,false,cancellationToken:stoppingToken);
        await channel.QueueDeclareAsync(MessagingNames.NotificationQueue,true,false,false,cancellationToken:stoppingToken);
        await channel.QueueBindAsync(MessagingNames.NotificationQueue,MessagingNames.SubmissionEventsExchange,MessagingNames.SubmissionGradedRoutingKey,cancellationToken:stoppingToken);
        var consumer=new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync+=async (_,ea)=>
        {
            var e=JsonSerializer.Deserialize<SubmissionGradedEvent>(Encoding.UTF8.GetString(ea.Body.Span));
            if(e is null){await channel.BasicNackAsync(ea.DeliveryTag,false,false,cancellationToken:stoppingToken);return;}
            try {
                store.Save(e);
                await File.AppendAllTextAsync("notifications.jsonl",JsonSerializer.Serialize(e)+Environment.NewLine,stoppingToken);
                await hub.Clients.Group($"submission:{e.SubmissionId}").SendAsync("SubmissionGraded",new SubmissionNotification(e.SubmissionId,e.StudentId,e.Score,e.Status,e.GradedAt),stoppingToken);
                logger.LogInformation("{Tag} Nhan event submission.graded: submission {Id} score={Score} -> da gui SignalR",StudentInfo.Tag,e.SubmissionId,e.Score);
                await channel.BasicAckAsync(ea.DeliveryTag,false,cancellationToken:stoppingToken);
            } catch { await channel.BasicNackAsync(ea.DeliveryTag,false,false,cancellationToken:stoppingToken); }
        };
        await channel.BasicConsumeAsync(MessagingNames.NotificationQueue,false,consumer,cancellationToken:stoppingToken);
        logger.LogInformation("{Tag} Notification.Api dang nghe event {Key}",StudentInfo.Tag,MessagingNames.SubmissionGradedRoutingKey);
        await Task.Delay(Timeout.InfiniteTimeSpan,stoppingToken);
    }
}
