namespace EduSubmit.Contracts;
public static class MessagingNames { public const string GradingQueue = "edusubmit.grading.jobs"; }
public sealed record SubmitAssignmentRequest(int AssignmentId, string StudentId, string AnswerText, int Priority = 1);
public sealed record GradingJobMessage(int SubmissionId, int AssignmentId, string StudentId, string AnswerText, DateTimeOffset SubmittedAt, int Priority = 1);
public sealed record SubmissionAcceptedResponse(int SubmissionId, string Status, string StatusUrl);
public sealed record SubmissionStatusResponse(int SubmissionId, string Status);
public static class GradingRules
{
    public static int Grade(string answer) => answer.Length switch { >= 80 => 10, >= 40 => 8, >= 12 => 6, _ => 3 };
}
