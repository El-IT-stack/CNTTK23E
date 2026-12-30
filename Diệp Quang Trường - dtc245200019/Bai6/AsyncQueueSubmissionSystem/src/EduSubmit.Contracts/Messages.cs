namespace EduSubmit.Contracts;

/// <summary>Ten hang doi va dinh danh chung giua Submission.Api va Grading.Worker.</summary>
public static class MessagingNames
{
    public const string GradingQueue = "edusubmit.grading.jobs";
}

/// <summary>Hop dong du lieu nop bai + BT1: them Priority = 1 o cuoi record co gia tri mac dinh.</summary>
public sealed record SubmitAssignmentRequest(
    int AssignmentId,
    string StudentId,
    string AnswerText,
    int Priority = 1);

public sealed record GradingJobMessage(
    int SubmissionId,
    int AssignmentId,
    string StudentId,
    string AnswerText,
    DateTimeOffset SubmittedAt,
    int Priority = 1);

public sealed record SubmissionAcceptedResponse(
    int SubmissionId,
    string Status,
    string StatusUrl);

public sealed record SubmissionStatusResponse(
    int SubmissionId,
    string Status);
