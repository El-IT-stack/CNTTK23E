namespace EduSubmit.Contracts;

public static class MessagingNames
{
    public const string GradingQueue = "edusubmit.grading.jobs";
    public const string SubmissionEventsExchange = "edusubmit.submission.events";
    public const string SubmissionReceivedRoutingKey = "submission.received";
    public const string SubmissionGradedRoutingKey = "submission.graded";
    public const string NotificationQueue = "edusubmit.notifications.submission-graded";
    public const string AnalyticsQueue = "edusubmit.analytics.submission-events";
}

public sealed record SubmitAssignmentRequest(
    string StudentId,
    string AssignmentCode,
    string AnswerText);

public sealed record GradingJobMessage(
    int SubmissionId,
    string StudentId,
    string AssignmentCode,
    string AnswerText,
    DateTimeOffset SubmittedAt);

public sealed record SubmissionReceivedEvent(
    int SubmissionId,
    string StudentId,
    string AssignmentCode,
    DateTimeOffset SubmittedAt);

public sealed record SubmissionGradedEvent(
    int SubmissionId,
    string StudentId,
    string AssignmentCode,
    double Score,
    string Feedback,
    DateTimeOffset GradedAt);

public sealed record SubmissionAcceptedResponse(
    int SubmissionId,
    string Status,
    string Message,
    DateTimeOffset SubmittedAt);

public sealed record SubmissionStatusResponse(
    int SubmissionId,
    string StudentId,
    string AssignmentCode,
    string Status,
    DateTimeOffset SubmittedAt);

public sealed record SubmissionNotification(
    int SubmissionId,
    string StudentId,
    string AssignmentCode,
    double Score,
    string Feedback,
    string Status,
    DateTimeOffset GradedAt);
