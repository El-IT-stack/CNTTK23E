using System.Collections.Concurrent;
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
