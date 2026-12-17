using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using var stop=new CancellationTokenSource();
Console.CancelKeyPress+=(_,e)=> {e.Cancel=true; stop.Cancel();};
var name=Environment.GetEnvironmentVariable("WORKER_NAME") ?? "W1";
var host=Environment.GetEnvironmentVariable("RabbitMq__HostName") ?? "localhost";
var delay=double.Parse(Environment.GetEnvironmentVariable("GRADING_DELAY_SECONDS") ?? "2",System.Globalization.CultureInfo.InvariantCulture);
int done=0,nacks=0;
try {
await using var connection=await new ConnectionFactory {HostName=host,AutomaticRecoveryEnabled=true,RequestedConnectionTimeout=TimeSpan.FromSeconds(3)}.CreateConnectionAsync(name,stop.Token);
await using var channel=await connection.CreateChannelAsync(cancellationToken:stop.Token);
await channel.QueueDeclareAsync(MessagingNames.GradingQueue,true,false,false,cancellationToken:stop.Token);
await channel.BasicQosAsync(0,1,false,stop.Token);
var consumer=new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync+=async (_,ea)=> {
 try {
  GradingJobMessage? job;
  try {job=JsonSerializer.Deserialize<GradingJobMessage>(ea.Body.Span);} catch(JsonException) {job=null;}
  if(job is null || job.SubmissionId<=0 || job.AssignmentId<=0 || string.IsNullOrWhiteSpace(job.StudentId) || string.IsNullOrWhiteSpace(job.AnswerText) || job.Priority is <1 or >3) {
   nacks++; Console.WriteLine($"[{name}] Thong diep hong -> nack requeue=false");
   await channel.BasicNackAsync(ea.DeliveryTag,false,false,stop.Token); return;
  }
  Console.WriteLine($"[{DateTimeOffset.Now:HH:mm:ss.fff}] [{name}] Nhan #{job.SubmissionId} (priority={job.Priority}) {(ea.Redelivered?"GIAO LAI":"")}");
  await Task.Delay(TimeSpan.FromSeconds(delay),stop.Token);
  int score=job.AnswerText.Length>=80?10:job.AnswerText.Length>=40?8:job.AnswerText.Length>=12?6:3;
  Console.WriteLine($"[{name}] Da cham submission {job.SubmissionId}: score={score}, student={job.StudentId}, priority={job.Priority}");
  await channel.BasicAckAsync(ea.DeliveryTag,false,stop.Token); done++;
 } catch(OperationCanceledException) when(stop.IsCancellationRequested) { }
 catch(Exception ex) {Console.Error.WriteLine(ex.Message); if(channel.IsOpen) { nacks++; await Task.Delay(500,stop.Token); await channel.BasicNackAsync(ea.DeliveryTag,false,true,stop.Token); }}
};
await channel.BasicConsumeAsync(MessagingNames.GradingQueue,false,consumer,stop.Token);
Console.WriteLine($"[{name}] Listening {MessagingNames.GradingQueue}");
try {await Task.Delay(Timeout.Infinite,stop.Token);} catch(OperationCanceledException) when(stop.IsCancellationRequested) { }
Console.WriteLine($"[{name}] Dung: {done} viec, {nacks} nack");
} catch(Exception ex) {Console.Error.WriteLine(ex.Message); Environment.ExitCode=1;}
