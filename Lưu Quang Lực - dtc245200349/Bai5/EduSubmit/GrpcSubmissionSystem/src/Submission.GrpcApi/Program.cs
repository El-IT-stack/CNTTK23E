using EduSubmit.Grpc;
using Grpc.Core;
using Grpc.Net.Client;
var builder=WebApplication.CreateBuilder(args);
var gradingUrl=builder.Configuration["GradingUrl"]??"http://localhost:5101";
builder.Services.AddSingleton(_=>GrpcChannel.ForAddress(gradingUrl));
builder.Services.AddSingleton(p=>new GradingService.GradingServiceClient(p.GetRequiredService<GrpcChannel>()));
var app=builder.Build();int nextId=1000;
app.MapGet("/",()=>new {service="Submission.GrpcApi",gradingUrl});
app.MapPost("/api/submissions",async(SubmitRequest r,GradingService.GradingServiceClient client,HttpContext ctx)=>{
 if(r.AssignmentId<=0||string.IsNullOrWhiteSpace(r.StudentId)||r.AnswerText is null)return Results.BadRequest(new{error="Can assignmentId > 0, studentId va answerText."});
 try{
  var reply=await client.GradeSubmissionAsync(new GradeSubmissionRequest{SubmissionId=Interlocked.Increment(ref nextId),AssignmentId=r.AssignmentId,StudentId=r.StudentId,AnswerText=r.AnswerText},deadline:DateTime.UtcNow.AddSeconds(3),cancellationToken:ctx.RequestAborted);
  return Results.Ok(new{reply.SubmissionId,reply.Score,reply.Feedback,reply.Grader});
 }catch(RpcException ex){return Results.Problem(title:"Dich vu cham bai khong phan hoi",detail:$"gRPC {ex.StatusCode}: {ex.Status.Detail}",statusCode:503);}
});
app.Run();
record SubmitRequest(int AssignmentId,string? StudentId,string? AnswerText);

