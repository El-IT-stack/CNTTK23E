using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
var builder=WebApplication.CreateBuilder(args); builder.WebHost.UseUrls("http://localhost:5200"); builder.Services.AddSingleton<SubmissionStore>(); builder.Services.AddSingleton<RabbitMqPublisher>();
var app=builder.Build(); app.MapGet("/",()=> $"Submission.Api (Bai 7) {StudentInfo.Tag} dang chay.");
app.MapPost("/api/submissions",async(HttpRequest http,SubmissionStore store,RabbitMqPublisher publisher,CancellationToken ct)=>{
    SubmitAssignmentRequest? request;
    try { request=await http.ReadFromJsonAsync<SubmitAssignmentRequest>(cancellationToken:ct); }
    catch(JsonException) { return Results.BadRequest(new{error="Invalid submission request."}); }
    if(request is null||request.AssignmentId<=0||string.IsNullOrWhiteSpace(request.StudentId)||string.IsNullOrWhiteSpace(request.AnswerText)) return Results.BadRequest(new{error="Invalid submission request."});
    var id=store.Create(); var job=new GradingJobMessage(id,request.AssignmentId,request.StudentId,request.AnswerText,DateTimeOffset.UtcNow);
    await publisher.PublishJobAsync(job,ct);
    await publisher.PublishReceivedAsync(new SubmissionReceivedEvent(id,request.AssignmentId,request.StudentId,DateTimeOffset.UtcNow),ct);
    return Results.Accepted($"/api/submissions/{id}",new SubmissionAcceptedResponse(id,"Processing",$"/api/submissions/{id}"));
});
app.MapGet("/api/submissions/{id:int}",(int id,SubmissionStore s)=>s.Get(id) is {} status?Results.Ok(new SubmissionStatusResponse(id,status)):Results.NotFound()); app.Run();
public sealed class SubmissionStore { private int next=StudentInfo.SubmissionIdBase; private readonly ConcurrentDictionary<int,string> statuses=new(); public int Create(){var id=Interlocked.Increment(ref next);statuses[id]="Processing";return id;} public string? Get(int id)=>statuses.GetValueOrDefault(id); }
public sealed class RabbitMqPublisher(IConfiguration config)
{
    private string Host=>config["RabbitMq:HostName"]??"localhost";
    public async Task PublishJobAsync(GradingJobMessage job,CancellationToken ct)
    {
        var factory=new ConnectionFactory{HostName=Host,ClientProvidedName=$"Submission.Api-{StudentInfo.Mssv}"}; await using var conn=await factory.CreateConnectionAsync(ct); await using var ch=await conn.CreateChannelAsync(cancellationToken:ct);
        await ch.QueueDeclareAsync(MessagingNames.GradingQueue,true,false,false,cancellationToken:ct);
        await ch.BasicPublishAsync("",MessagingNames.GradingQueue,false,new BasicProperties{ContentType="application/json",MessageId=job.SubmissionId.ToString(),Persistent=true},Encoding.UTF8.GetBytes(JsonSerializer.Serialize(job)),ct);
    }
    public async Task PublishReceivedAsync(SubmissionReceivedEvent evt,CancellationToken ct)
    {
        var factory=new ConnectionFactory{HostName=Host,ClientProvidedName=$"Submission.Api-{StudentInfo.Mssv}"}; await using var conn=await factory.CreateConnectionAsync(ct); await using var ch=await conn.CreateChannelAsync(cancellationToken:ct);
        await ch.ExchangeDeclareAsync(MessagingNames.SubmissionEventsExchange,ExchangeType.Topic,true,false,cancellationToken:ct);
        await ch.BasicPublishAsync(MessagingNames.SubmissionEventsExchange,MessagingNames.SubmissionReceivedRoutingKey,false,new BasicProperties{ContentType="application/json",MessageId=evt.SubmissionId.ToString(),Persistent=true},Encoding.UTF8.GetBytes(JsonSerializer.Serialize(evt)),ct);
    }
}
