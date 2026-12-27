using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
var worker=Environment.GetEnvironmentVariable("WORKER_NAME")??"W1";
var delay=int.TryParse(Environment.GetEnvironmentVariable("GRADING_DELAY_SECONDS"),out var d)?d:2;
// Manual ACK is the default; enable GRADING_AUTO_ACK only for a deliberate auto-ack demonstration.
var autoAck=string.Equals(Environment.GetEnvironmentVariable("GRADING_AUTO_ACK"),"true",StringComparison.OrdinalIgnoreCase);
var factory=new ConnectionFactory{HostName=Environment.GetEnvironmentVariable("RabbitMq_HostName")??"localhost"};
await using var connection=await factory.CreateConnectionAsync();await using var channel=await connection.CreateChannelAsync();
// Durable queue + prefetch 1 keep work available and limit each consumer to one unacked job.
await channel.QueueDeclareAsync(MessagingNames.GradingQueue,true,false,false,null);await channel.BasicQosAsync(0,1,false);
var consumer=new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync+=async (_,ea)=>{
 GradingJobMessage? job;
 try{job=JsonSerializer.Deserialize<GradingJobMessage>(ea.Body.Span,new JsonSerializerOptions(JsonSerializerDefaults.Web));if(job is null){await channel.BasicNackAsync(ea.DeliveryTag,false,false);return;}}
 catch(JsonException){Console.WriteLine($"[{worker}] JSON hong; bo message");await channel.BasicNackAsync(ea.DeliveryTag,false,false);return;}
 var length=job.AnswerText.Trim().Length;var score=length>=80?10:length>=40?8:length>=12?6:3;
 await Task.Delay(TimeSpan.FromSeconds(delay));Console.WriteLine($"[{worker}] Da cham submission {job.SubmissionId}: score={score}, student={job.StudentId}, priority={job.Priority}{(ea.Redelivered?", GIAO LAI":"")}");await channel.BasicAckAsync(ea.DeliveryTag,false);
};
await channel.BasicConsumeAsync(MessagingNames.GradingQueue,autoAck,consumer);Console.WriteLine($"[{worker}] Dang cho bai... autoAck={autoAck}");await Task.Delay(Timeout.Infinite);




