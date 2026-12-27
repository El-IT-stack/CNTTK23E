using System.Collections.Concurrent;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
var builder=WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls("http://localhost:5000");
builder.Services.AddSingleton<SubmissionStore>();
builder.Services.AddSingleton<RabbitMqPublisher>();
var app=builder.Build();
app.MapGet("/",()=>Results.Ok(new { service="EduSubmit Submission API",queue=MessagingNames.GradingQueue }));
app.MapPost("/api/submissions",async (HttpRequest request,SubmissionStore store,RabbitMqPublisher publisher,CancellationToken ct)=>{
 SubmitAssignmentRequest? input;
 try{input=await JsonSerializer.DeserializeAsync<SubmitAssignmentRequest>(request.Body,new JsonSerializerOptions(JsonSerializerDefaults.Web),ct);}catch(JsonException){return Results.BadRequest(new {error="JSON khong hop le"});}
 if(input is null||string.IsNullOrWhiteSpace(input.StudentId)||string.IsNullOrWhiteSpace(input.AnswerText))return Results.BadRequest(new {error="studentId va answerText la bat buoc"});
 if(input.Priority is <1 or >3)return Results.BadRequest(new {error="priority phai tu 1 den 3"});
 var id=store.Create(); var statusUrl=$"/api/submissions/{id}";
 await publisher.PublishAsync(new GradingJobMessage(id,input.AssignmentId,input.StudentId,input.AnswerText,DateTimeOffset.UtcNow,input.Priority),ct);
 return Results.Accepted(statusUrl,new SubmissionAcceptedResponse(id,"Processing",statusUrl));
});
app.MapGet("/api/submissions/{submissionId:int}",(int submissionId,SubmissionStore store)=>store.Get(submissionId) is { } status?Results.Ok(new SubmissionStatusResponse(submissionId,status)):Results.NotFound());
app.Run();
public sealed class SubmissionStore { private readonly ConcurrentDictionary<int,string> _items=new();private int _last=1000;public int Create(){var id=Interlocked.Increment(ref _last);_items[id]="Processing";return id;}public string? Get(int id)=>_items.TryGetValue(id,out var s)?s:null; }
public sealed class RabbitMqPublisher { private readonly IConnection _connection;public RabbitMqPublisher(){var factory=new ConnectionFactory{HostName=Environment.GetEnvironmentVariable("RabbitMq_HostName")??"localhost"};_connection=factory.CreateConnectionAsync().GetAwaiter().GetResult();} public async Task PublishAsync(GradingJobMessage job,CancellationToken ct){await using var ch=await _connection.CreateChannelAsync(cancellationToken:ct);await ch.QueueDeclareAsync(MessagingNames.GradingQueue,true,false,false,null,cancellationToken:ct);var body=JsonSerializer.SerializeToUtf8Bytes(job,new JsonSerializerOptions(JsonSerializerDefaults.Web));await ch.BasicPublishAsync("",MessagingNames.GradingQueue,false,new BasicProperties{ContentType="application/json",MessageId=job.SubmissionId.ToString(),Persistent=true},body,ct);} }

