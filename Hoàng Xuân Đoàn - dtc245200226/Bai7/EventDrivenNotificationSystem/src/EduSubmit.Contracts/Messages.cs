// Shared contracts for assignment submission jobs and grading notifications.
namespace EduSubmit.Contracts;

public static class MessagingNames
{
    // Part 2: one grading job is handled by one worker.
    public const string GradingQueue = "edusubmit.grading.jobs";

    // Part 3: an event exchange can deliver copies to each bound queue.
    public const string SubmissionEventsExchange = "edusubmit.submission.events";
    public const string SubmissionGradedRoutingKey = "submission.graded";

    // Private queue owned by Notification.Api.
    public const string NotificationQueue = "edusubmit.notifications.submission-graded";
}

public sealed record SubmitAssignmentRequest(
    int AssignmentId,
    string StudentId,
    string AnswerText);

public sealed record GradingJobMessage(
    int SubmissionId,
    int AssignmentId,
    string StudentId,
    string AnswerText,
    DateTimeOffset SubmittedAt);

public sealed record SubmissionGradedEvent(
    int SubmissionId,
    int AssignmentId,
    string StudentId,
    int Score,
    string Status,
    DateTimeOffset GradedAt);

public sealed record SubmissionAcceptedResponse(
    int SubmissionId,
    string Status,
    string StatusUrl);

public sealed record SubmissionStatusResponse(
    int SubmissionId,
    string Status);

// Compact payload sent from Notification.Api to the browser through SignalR.
public sealed record SubmissionNotification(
    int SubmissionId,
    string StudentId,
    int Score,
    string Status,
    DateTimeOffset GradedAt);
