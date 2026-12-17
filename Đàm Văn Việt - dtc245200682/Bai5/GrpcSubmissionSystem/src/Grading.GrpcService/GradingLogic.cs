using EduSubmit.Grpc;
using Grpc.Core;

namespace Grading.GrpcService;

public static class GradingLogic
{
    public static GradeSubmissionReply Grade(GradeSubmissionRequest request)
    {
        if (request.SubmissionId <= 0 || request.AssignmentId <= 0 ||
            string.IsNullOrWhiteSpace(request.StudentId) || string.IsNullOrWhiteSpace(request.AnswerText))
            throw new RpcException(new Status(StatusCode.InvalidArgument,
                "Can submission_id, assignment_id duong, student_id va answer_text khong rong."));

        var score = request.AnswerText.Trim().Length switch
        {
            >= 80 => 10,
            >= 40 => 8,
            >= 12 => 6,
            _ => 3
        };
        return new GradeSubmissionReply
        {
            SubmissionId = request.SubmissionId,
            Score = score,
            Feedback = score >= 8
                ? "Bai nop co cau tra loi ro rang, du thong tin chinh."
                : "Bai nop can bo sung lap luan va vi du cu the hon.",
            Grader = "Grading.GrpcService"
        };
    }
}
