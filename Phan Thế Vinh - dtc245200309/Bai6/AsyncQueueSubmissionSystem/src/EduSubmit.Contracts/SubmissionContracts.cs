namespace EduSubmit.Contracts;

public sealed record CreateSubmissionRequest(
    string? StudentId,
    string? AssignmentId,
    string? AnswerText,
    int Priority = 2);

public sealed record GradingJobMessage(
    Guid SubmissionId,
    string StudentId,
    string AssignmentId,
    string AnswerText,
    int Priority,
    DateTimeOffset SubmittedAtUtc);

public sealed record GradingResultMessage(
    Guid SubmissionId,
    string StudentId,
    int Priority,
    int Score,
    string Feedback,
    DateTimeOffset GradedAtUtc);

public sealed record SubmissionStatusResponse(
    Guid SubmissionId,
    string StudentId,
    string AssignmentId,
    int Priority,
    string Status,
    int? Score,
    string? Feedback,
    DateTimeOffset SubmittedAtUtc,
    DateTimeOffset? GradedAtUtc);

public sealed class RabbitMqOptions
{
    public const string SectionName = "RabbitMq";

    public string HostName { get; set; } = "localhost";
    public int Port { get; set; } = 5672;
    public string VirtualHost { get; set; } = "/";
    public string UserName { get; set; } = "guest";
    public string Password { get; set; } = "guest";
    public string JobsQueueName { get; set; } = "edusubmit.grading.jobs";
    public string ResultsQueueName { get; set; } = "edusubmit.grading.results";
}

