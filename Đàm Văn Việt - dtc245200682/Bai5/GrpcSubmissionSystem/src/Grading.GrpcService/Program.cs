using Grading.GrpcService;
using EduSubmit.Grpc;
using Grpc.Core;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddGrpc();
builder.Services.AddSingleton<GradeStore>();
var app = builder.Build();
app.MapGrpcService<Grading.GrpcService.Services.GradingService>();
app.MapGet("/", () => "Grading.GrpcService dang chay. gRPC :5101, REST benchmark :5102.");

// BT3 uses the same grading function, without persistence or log for BENCH.
app.MapPost("/api/grading", (BenchmarkRequest request) =>
{
    try
    {
        var reply = GradingLogic.Grade(new GradeSubmissionRequest
        {
            SubmissionId = request.SubmissionId,
            AssignmentId = request.AssignmentId,
            StudentId = request.StudentId ?? "",
            AnswerText = request.AnswerText ?? ""
        });
        return Results.Ok(new { reply.SubmissionId, reply.Score, reply.Feedback, reply.Grader });
    }
    catch (RpcException ex)
    {
        return Results.BadRequest(new { error = ex.Status.Detail });
    }
});
app.Run();

record BenchmarkRequest(int SubmissionId, int AssignmentId, string? StudentId, string? AnswerText);
