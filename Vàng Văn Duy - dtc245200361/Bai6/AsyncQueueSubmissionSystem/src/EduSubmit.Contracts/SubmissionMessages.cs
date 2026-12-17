namespace EduSubmit.Contracts;

public sealed record SubmitAssignmentRequest(
    int AssignmentId,
    string? StudentId,
    string? AnswerText,
    int Priority = 1);

public sealed record GradingJob(
    Guid SubmissionId,
    int AssignmentId,
    string StudentId,
    string AnswerText,
    int Priority,
    DateTimeOffset SubmittedAt);

public sealed record GradingResult(
    Guid SubmissionId,
    int Score,
    string Feedback,
    string Grader,
    DateTimeOffset CompletedAt);

public sealed record SubmissionStatus(
    Guid SubmissionId,
    string Status,
    int? Score,
    string? Feedback,
    string? Grader,
    int Priority,
    DateTimeOffset SubmittedAt,
    DateTimeOffset? CompletedAt);
