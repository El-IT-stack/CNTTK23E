namespace EduSubmit.Contracts;

public sealed record SubmissionJob(
    Guid SubmissionId,
    int AssignmentId,
    string StudentId,
    string? AnswerText,
    int Priority,
    DateTimeOffset SubmittedAtUtc);
