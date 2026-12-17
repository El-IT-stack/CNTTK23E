namespace EduSubmit.Contracts;

public static class QueueNames
{
    public const string Grading = "edusubmit.grading";
    public const string Results = "edusubmit.grading.results";
}

public sealed record SubmissionJob(
    Guid SubmissionId,
    int AssignmentId,
    string StudentCode,
    string RepositoryUrl,
    string AnswerText,
    DateTimeOffset SubmittedAt);

public sealed record GradingResult(
    Guid SubmissionId,
    string StudentCode,
    string Status,
    int? Score,
    string? Feedback,
    DateTimeOffset OccurredAt);
