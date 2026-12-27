namespace Submission.Api.Models;

/// <summary>Request body for submitting an assignment for asynchronous grading.</summary>
public sealed record SubmitSubmissionRequest(
    int AssignmentId,
    string? StudentId,
    string? AnswerText,
    int Priority);

/// <summary>Response returned after a submission has been queued.</summary>
public sealed record SubmissionAcceptedResponse(
    Guid SubmissionId,
    string Status,
    string StatusUrl,
    int Priority);

/// <summary>Current state of a queued assignment submission.</summary>
public sealed record SubmissionStatusResponse(
    Guid SubmissionId,
    string Status,
    int Priority,
    int? Score,
    string? Feedback,
    DateTimeOffset SubmittedAtUtc,
    DateTimeOffset? GradedAtUtc);
