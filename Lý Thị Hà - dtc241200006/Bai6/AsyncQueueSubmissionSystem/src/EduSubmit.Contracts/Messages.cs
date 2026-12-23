namespace EduSubmit.Contracts;

public static class MessagingNames
{
    public const string GradingQueue = "edusubmit.grading.jobs";
}

// BT1: Them truong Priority (mac dinh 1 = thuong, 2 = cao, 3 = khan) o CUOI record
// de giu tuong thich nguoc voi cac client cu khong gui truong priority.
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
    string StatusUrl,
    int Priority);

public sealed record SubmissionStatusResponse(
    int SubmissionId,
    int AssignmentId,
    string StudentId,
    int Priority,
    string Status,
    DateTimeOffset SubmittedAt,
    int? Score = null,
    string? GradedBy = null,
    DateTimeOffset? GradedAt = null);

public sealed record UpdateSubmissionResultRequest(
    int Score,
    string GradedBy);
