using EduSubmit.Grpc;
using Grpc.Core;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddGrpc();

var app = builder.Build();

app.MapGrpcService<GradingGrpcService>();
app.MapGet("/", () => "Grading gRPC service is running.");

app.Run();

public sealed class GradingGrpcService : GradingService.GradingServiceBase
{
    public override Task<GradeSubmissionReply> GradeSubmission(
        GradeSubmissionRequest request,
        ServerCallContext context)
    {
        var normalizedAnswer = request.AnswerText.Trim();
        var score = normalizedAnswer.Length switch
        {
            >= 80 => 10,
            >= 40 => 8,
            >= 12 => 6,
            _ => 3
        };
        var feedback = score >= 8
            ? "Bai nop co cau tra loi ro rang, du thong tin chinh."
            : "Bai nop can bo sung lap luan va vi du cu the hon.";

        Console.WriteLine($"[Grading] cham bai {request.SubmissionId}...");

        return Task.FromResult(new GradeSubmissionReply
        {
            SubmissionId = request.SubmissionId,
            Score = score,
            Feedback = feedback,
            Grader = "Grading.GrpcService"
        });
    }
}
