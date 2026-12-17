using System.Text.Json;
using Messaging.Contracts;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Configuration;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
public sealed class QueueWorker(IConnection connection, IConfiguration config, ILogger<QueueWorker> logger) : BackgroundService {
 protected override async Task ExecuteAsync(CancellationToken stoppingToken) {
  var name=config["Worker:Name"] ?? "W1";
  int done=0, nacks=0;
  await using var channel=await connection.CreateChannelAsync(cancellationToken:stoppingToken);
  await channel.QueueDeclareAsync(QueueNames.TaskQueue,true,false,false,cancellationToken:stoppingToken);
  await channel.BasicQosAsync(0,ushort.Parse(config["Worker:PrefetchCount"] ?? "1"),false,stoppingToken);
  var consumer=new AsyncEventingBasicConsumer(channel);
  consumer.ReceivedAsync+=async (_,ea)=> {
   try {
    TaskMessage? task;
    try { task=JsonSerializer.Deserialize<TaskMessage>(ea.Body.Span); }
    catch(JsonException) { task=null; }
    if(task is null || string.IsNullOrWhiteSpace(task.TaskId) || string.IsNullOrWhiteSpace(task.TaskName) || task.Priority is <1 or >3) {
     nacks++; logger.LogWarning("[{Name}] Thong diep hong -> nack requeue=false",name);
     await channel.BasicNackAsync(ea.DeliveryTag,false,false,stoppingToken); return;
    }
    if(task.TaskName.StartsWith("tam-thoi") && !ea.Redelivered) {
     nacks++; logger.LogWarning("[{Name}] {Id} loi tam thoi -> nack requeue=true",name,task.TaskId);
     await Task.Delay(300,stoppingToken);
     await channel.BasicNackAsync(ea.DeliveryTag,false,true,stoppingToken); return;
    }
    logger.LogInformation("[{Name}] Nhan {Id} (uu tien {Priority}) {Redelivery}",name,task.TaskId,task.Priority,ea.Redelivered?"GIAO LAI":"");
    double seconds=task.Priority==3?1:double.Parse(config["Worker:DelaySeconds"] ?? "2",System.Globalization.CultureInfo.InvariantCulture);
    await Task.Delay(TimeSpan.FromSeconds(seconds),stoppingToken);
    await channel.BasicAckAsync(ea.DeliveryTag,false,stoppingToken); done++;
    logger.LogInformation("[{Name}] Xong {Id} -> ack. Tong {Done}",name,task.TaskId,done);
   } catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested) { }
   catch(Exception ex) { logger.LogError(ex,"Loi tam; tra lai hang doi"); if(channel.IsOpen) { nacks++; await Task.Delay(500,stoppingToken); await channel.BasicNackAsync(ea.DeliveryTag,false,true,stoppingToken); } }
  };
  await channel.BasicConsumeAsync(QueueNames.TaskQueue,false,consumer,stoppingToken);
  logger.LogInformation("[{Name}] Listening {Queue}",name,QueueNames.TaskQueue);
  try { await Task.Delay(Timeout.Infinite,stoppingToken); }
  catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested) { }
  finally { logger.LogInformation("[{Name}] Dung: {Done} viec xong, {Nacks} lan nack",name,done,nacks); }
 }
}
