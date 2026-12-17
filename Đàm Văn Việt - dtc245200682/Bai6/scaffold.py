from pathlib import Path
import subprocess
ROOT=Path(__file__).parent
def put(name, text):
 p=ROOT/name; p.parent.mkdir(parents=True,exist_ok=True); p.write_text(text.strip()+'\n',encoding='utf-8')
def commit(message):
 for args in [('add','.'),('commit','-m',message)]:
  subprocess.run(['git','-c','safe.directory='+ROOT.as_posix(),'-C',str(ROOT),*args],check=True)
def project(solution,name,kind,reference=None,rabbit=False):
 sdk='Microsoft.NET.Sdk.Web' if kind=='web' else 'Microsoft.NET.Sdk'
 props='<TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable>'
 if kind in ('console','worker'): props+='<OutputType>Exe</OutputType>'
 items=''
 if reference: items+=f'<ProjectReference Include="../{reference}/{reference}.csproj" />'
 if rabbit: items+='<PackageReference Include="RabbitMQ.Client" Version="7.2.2" />'
 if kind=='worker': items+='<FrameworkReference Include="Microsoft.AspNetCore.App" />'
 put(f'{solution}/src/{name}/{name}.csproj',f'<Project Sdk="{sdk}"><PropertyGroup>{props}</PropertyGroup><ItemGroup>{items}</ItemGroup></Project>')
demo='TaskQueueDemo'; edu='AsyncQueueSubmissionSystem'
for sol,projects in [(demo,[('Messaging.Contracts','lib',None,False),('MessageSender','console','Messaging.Contracts',True),('TaskProcessor','worker','Messaging.Contracts',True)]),(edu,[('EduSubmit.Contracts','lib',None,False),('Submission.Api','web','EduSubmit.Contracts',True),('Grading.Worker','console','EduSubmit.Contracts',True),('Notification.Worker','console','EduSubmit.Contracts',True)])]:
 for p in projects: project(sol,*p)
 put(sol+'/'+sol+'.slnx','<Solution>'+''.join(f'<Project Path="src/{p[0]}/{p[0]}.csproj" />' for p in projects)+'</Solution>')
put(demo+'/src/Messaging.Contracts/TaskMessage.cs','''namespace Messaging.Contracts;
public static class QueueNames { public const string TaskQueue = "demo.task.queue"; }
public sealed record TaskMessage(string TaskId, string TaskName, int Priority, DateTimeOffset CreatedAt);
''')
put(edu+'/src/EduSubmit.Contracts/Messages.cs','''namespace EduSubmit.Contracts;
public static class MessagingNames { public const string GradingQueue = "edusubmit.grading.jobs"; }
public sealed record SubmitAssignmentRequest(int AssignmentId, string? StudentId, string? AnswerText, int Priority = 1);
public sealed record GradingJobMessage(int SubmissionId, int AssignmentId, string StudentId, string AnswerText, DateTimeOffset SubmittedAt, int Priority = 1);
public sealed record SubmissionAcceptedResponse(int SubmissionId, string Status, string StatusUrl);
public sealed record SubmissionStatusResponse(int SubmissionId, string Status);
''')
commit('Bai6 - B2 E1: tao hai solution va hop dong Priority mac dinh')
put(demo+'/src/MessageSender/Program.cs','''using System.Text;
using System.Text.Json;
using Messaging.Contracts;
using RabbitMQ.Client;
try {
bool broken = args.FirstOrDefault() == "hong";
int count = broken ? 1 : args.Length == 0 ? 5 : int.Parse(args[0]);
string name = args.Length > 1 ? args[1] : "Cham bai";
int priority = args.Length > 2 ? int.Parse(args[2]) : 1;
if (count is < 1 or > 1000 || priority is < 1 or > 3) throw new ArgumentException("count 1..1000, priority 1..3");
var factory = new ConnectionFactory { HostName = Environment.GetEnvironmentVariable("RabbitMQ__HostName") ?? "localhost", RequestedConnectionTimeout = TimeSpan.FromSeconds(3) };
await using var connection = await factory.CreateConnectionAsync("MessageSender");
await using var channel = await connection.CreateChannelAsync(new CreateChannelOptions(true, true));
await channel.QueueDeclareAsync(QueueNames.TaskQueue, true, false, false);
for (int i=1; i<=count; i++) {
 var task = new TaskMessage($"TASK-{Guid.NewGuid():N}-{i:0000}", $"{name} {i}", priority, DateTimeOffset.UtcNow);
 var body = Encoding.UTF8.GetBytes(broken ? "{ day-khong-phai-json" : JsonSerializer.Serialize(task));
 await channel.BasicPublishAsync("", QueueNames.TaskQueue, true, new BasicProperties { Persistent=true, ContentType="application/json", MessageId=task.TaskId }, body);
 Console.WriteLine($"Da gui {task.TaskId}: {task.TaskName}, priority={priority}, {body.Length} byte");
}
Console.WriteLine($"Da dua {count} viec vao {QueueNames.TaskQueue}; khong cho xu ly.");
} catch (Exception e) { Console.Error.WriteLine(e.Message); Environment.ExitCode=1; }
''')
commit('Bai6 - B4: MessageSender JSON persistent va publisher confirms')
put(demo+'/src/TaskProcessor/Program.cs','''using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.DependencyInjection;
using RabbitMQ.Client;
var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddSingleton<IConnection>(_ => new ConnectionFactory {
 HostName=builder.Configuration["RabbitMQ:HostName"] ?? "localhost",
 AutomaticRecoveryEnabled=true, NetworkRecoveryInterval=TimeSpan.FromSeconds(10),
 RequestedConnectionTimeout=TimeSpan.FromSeconds(3)
}.CreateConnectionAsync("TaskProcessor").GetAwaiter().GetResult());
builder.Services.AddHostedService<QueueWorker>();
await builder.Build().RunAsync();
''')
put(demo+'/src/TaskProcessor/QueueWorker.cs','''using System.Text.Json;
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
''')
put(demo+'/src/TaskProcessor/appsettings.json','{"RabbitMQ":{"HostName":"localhost"},"Worker":{"Name":"W1","DelaySeconds":2,"PrefetchCount":1}}')
commit('Bai6 - B7 B8: BackgroundService ack nack prefetch va thong ke')
put(edu+'/src/Submission.Api/Program.cs','''using System.Collections.Concurrent;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
var builder=WebApplication.CreateBuilder(args);
builder.Services.AddSingleton<SubmissionStore>();
builder.Services.AddSingleton<RabbitMqPublisher>();
var app=builder.Build();
app.MapGet("/",()=>Results.Ok(new {service="EduSubmit Async Queue",status="Ready"}));
app.MapPost("/api/submissions",async (SubmitAssignmentRequest request,SubmissionStore store,RabbitMqPublisher publisher,CancellationToken ct)=> {
 if(request.AssignmentId<=0 || string.IsNullOrWhiteSpace(request.StudentId) || string.IsNullOrWhiteSpace(request.AnswerText)) return Results.BadRequest(new {error="assignmentId > 0; studentId va answerText la bat buoc."});
 if(request.Priority is <1 or >3) return Results.BadRequest(new {error="priority chi nhan 1 (thuong), 2 (cao), 3 (khan)."});
 int id=store.NextId();
 var job=new GradingJobMessage(id,request.AssignmentId,request.StudentId,request.AnswerText,DateTimeOffset.UtcNow,request.Priority);
 try { await publisher.PublishAsync(job,ct); }
 catch(Exception ex) when(!ct.IsCancellationRequested) { app.Logger.LogError(ex,"Khong gui duoc viec {Id}",id); return Results.Problem("RabbitMQ khong san sang; chua xac nhan tiep nhan bai.",statusCode:503); }
 store.Accept(id);
 return Results.Accepted($"/api/submissions/{id}",new SubmissionAcceptedResponse(id,"Processing",$"/api/submissions/{id}"));
});
app.MapGet("/api/submissions/{id:int}",(int id,SubmissionStore store)=>store.Contains(id)?Results.Ok(new SubmissionStatusResponse(id,"Processing")):Results.NotFound());
app.Run();
public sealed class SubmissionStore {
 private int next=1000;
 private readonly ConcurrentDictionary<int,string> statuses=new();
 public int NextId()=>Interlocked.Increment(ref next);
 public void Accept(int id)=>statuses[id]="Processing";
 public bool Contains(int id)=>statuses.ContainsKey(id);
}
public sealed class RabbitMqPublisher(IConfiguration config) : IAsyncDisposable {
 private IConnection? connection;
 private readonly SemaphoreSlim gate=new(1,1);
 public async Task PublishAsync(GradingJobMessage job,CancellationToken ct) {
  using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct); timeout.CancelAfter(TimeSpan.FromSeconds(5));
  var token=timeout.Token;
  await gate.WaitAsync(token);
  try {
   if(connection is null || !connection.IsOpen) {
    if(connection is not null) await connection.DisposeAsync();
    connection=await new ConnectionFactory { HostName=config["RabbitMq:HostName"] ?? "localhost", RequestedConnectionTimeout=TimeSpan.FromSeconds(3), AutomaticRecoveryEnabled=true }.CreateConnectionAsync("Submission.Api",token);
   }
   await using var channel=await connection.CreateChannelAsync(new CreateChannelOptions(true,true),token);
   await channel.QueueDeclareAsync(MessagingNames.GradingQueue,true,false,false,cancellationToken:token);
   await channel.BasicPublishAsync("",MessagingNames.GradingQueue,true,new BasicProperties {Persistent=true,ContentType="application/json",MessageId=job.SubmissionId.ToString()},JsonSerializer.SerializeToUtf8Bytes(job),token);
  } finally { gate.Release(); }
 }
 public async ValueTask DisposeAsync() { if(connection is not null) await connection.DisposeAsync(); gate.Dispose(); }
}
''')
put(edu+'/src/Submission.Api/appsettings.json','{"RabbitMq":{"HostName":"localhost"}}')
commit('Bai6 - E3 BT1: API 202 statusUrl validate va broker timeout')
worker='''using System.Text.Json;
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
'''
put(edu+'/src/Grading.Worker/Program.cs',worker)
commit('Bai6 - E5: Grading.Worker cham 2 giay ACK sau xu ly')
notification=worker.replace('?? "W1"','?? "Notification"').replace('Console.WriteLine($"[{name}] Da cham submission {job.SubmissionId}: score={score}, student={job.StudentId}, priority={job.Priority}");','Console.WriteLine($"[{name}] Ghi nhat ky submission {job.SubmissionId}, student={job.StudentId}");').replace('int score=job.AnswerText.Length>=80?10:job.AnswerText.Length>=40?8:job.AnswerText.Length>=12?6:3;','// BT4: chi ghi nhat ky, khong cham bai.')
put(edu+'/src/Notification.Worker/Program.cs',notification)
commit('Bai6 - BT4: Notification consumer de thu competing consumers')
