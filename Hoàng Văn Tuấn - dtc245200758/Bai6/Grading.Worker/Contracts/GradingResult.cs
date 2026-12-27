namespace EduSubmit.Contracts;

public sealed record GradingResult(
    Guid SubmissionId,
    int Score,
    string Feedback,
    int Priority,
    DateTimeOffset GradedAtUtc);
