using EduSubmit.Grpc;
using Grpc.Core;

namespace Grading.GrpcService.Services;

public sealed class GradingService(SubmissionStore store) : global::EduSubmit.Grpc.GradingService.GradingServiceBase
{
    public override Task<GradeSubmissionReply> GradeSubmission(GradeSubmissionRequest request, ServerCallContext context)
    {
        ValidateStudentId(request.StudentId);
        if (request.SubmissionId <= 0 || request.AssignmentId <= 0)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "submission_id and assignment_id must be positive."));
        }

        var answer = request.AnswerText.Trim();
        var score = answer.Length switch
        {
            >= 80 => 10,
            >= 40 => 8,
            >= 12 => 6,
            _ => 3
        };
        var feedback = score >= 8
            ? "Bai nop co cau tra loi ro rang, du thong tin chinh."
            : "Bai nop can bo sung lap luan va vi du cu the hon.";

        store.Add(new GradeRecord
        {
            SubmissionId = request.SubmissionId,
            AssignmentId = request.AssignmentId,
            StudentId = request.StudentId.Trim(),
            Score = score,
            Feedback = feedback,
            GradedAt = DateTimeOffset.UtcNow.ToString("O")
        });

        return Task.FromResult(new GradeSubmissionReply
        {
            SubmissionId = request.SubmissionId,
            Score = score,
            Feedback = feedback,
            Grader = "Grading.GrpcService"
        });
    }

    public override Task<HistoryReply> GetSubmissionHistory(HistoryRequest request, ServerCallContext context)
    {
        ValidateStudentId(request.StudentId);
        var reply = new HistoryReply { StudentId = request.StudentId.Trim() };
        reply.Records.AddRange(store.History(request.StudentId.Trim()));
        return Task.FromResult(reply);
    }

    public override async Task WatchSubmissions(WatchRequest request, IServerStreamWriter<GradeRecord> responseStream, ServerCallContext context)
    {
        ValidateStudentId(request.StudentId);
        var (reader, unsubscribe) = store.Subscribe(request.StudentId.Trim());
        try
        {
            await foreach (var record in reader.ReadAllAsync(context.CancellationToken))
            {
                await responseStream.WriteAsync(record);
            }
        }
        catch (OperationCanceledException) when (context.CancellationToken.IsCancellationRequested)
        {
            // The client ended the stream.
        }
        finally
        {
            unsubscribe();
        }
    }

    private static void ValidateStudentId(string studentId)
    {
        if (string.IsNullOrWhiteSpace(studentId))
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "student_id is required."));
        }
    }
}
