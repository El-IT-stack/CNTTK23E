using System.Text.Json;
using Messaging.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using Microsoft.Extensions.Hosting;

public sealed class QueueWorker(IConnection connection, IConfiguration config, ILogger<QueueWorker> logger) : BackgroundService
{
 private long processed, nacks;
 protected override async Task ExecuteAsync(CancellationToken stoppingToken)
 {
  await using var channel=await connection.CreateChannelAsync(cancellationToken:stoppingToken);
  await channel.QueueDeclareAsync(QueueNames.TaskQueue,true,false,false,null,cancellationToken:stoppingToken);
  ushort prefetch=ushort.TryParse(config["Worker:PrefetchCount"],out var p)?p:(ushort)1;
  // Prefetch caps unacknowledged work per consumer; autoAck:false lets the broker redeliver after interruption.
  await channel.BasicQosAsync(0,prefetch,false,stoppingToken);
  var consumer=new AsyncEventingBasicConsumer(channel);
  consumer.ReceivedAsync += async (_,ea) => {
   try {
    var task=JsonSerializer.Deserialize<TaskMessage>(ea.Body.Span);
    if(task is null){await channel.BasicNackAsync(ea.DeliveryTag,false,false);Interlocked.Increment(ref nacks);return;}
    if(task.TaskName.Contains("tam-thoi",StringComparison.OrdinalIgnoreCase) && !ea.Redelivered){await channel.BasicNackAsync(ea.DeliveryTag,false,true);Interlocked.Increment(ref nacks);return;}
    await Task.Delay(TimeSpan.FromSeconds(int.TryParse(config["Worker:DelaySeconds"],out var d)?d:1),stoppingToken);
    logger.LogInformation("[{Worker}] Da xu ly {TaskId}: {TaskName}, priority={Priority}{Redelivery}",config["Worker:Name"]??"TaskWorker",task.TaskId,task.TaskName,task.Priority,ea.Redelivered?" GIAO LAI":"");
    await channel.BasicAckAsync(ea.DeliveryTag,false);Interlocked.Increment(ref processed);
   } catch(JsonException){await channel.BasicNackAsync(ea.DeliveryTag,false,false);Interlocked.Increment(ref nacks);}
  };
  await channel.BasicConsumeAsync(QueueNames.TaskQueue,false,consumer,cancellationToken:stoppingToken);
  try{await Task.Delay(Timeout.Infinite,stoppingToken);}catch(OperationCanceledException){}
  logger.LogInformation("Tong so viec da xu ly: {Processed}; tong so nack: {Nacks}",processed,nacks);
 }
}


