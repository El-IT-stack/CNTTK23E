namespace EduSubmit.Contracts;

public static class MessagingNames
{
    public const string GradingQueue = "edusubmit.grading.jobs";
    public const string SubmissionEventsExchange = "edusubmit.submission.events";
    public const string SubmissionGradedRoutingKey = "submission.graded";
    public const string NotificationQueue = "edusubmit.notifications.submission-graded";

    // BT1: bo sung su kien submission.received va Analytics.Worker
    public const string SubmissionReceivedRoutingKey = "submission.received";
    public const string AnalyticsQueue = "edusubmit.analytics.submission-events";
}

public record SubmitAssignmentRequest(
    int AssignmentId,
    string StudentId,
    string AnswerText
);

public record GradingJobMessage(
    int SubmissionId,
    int AssignmentId,
    string StudentId,
    string AnswerText,
    DateTimeOffset SubmittedAt
);

public record SubmissionReceivedEvent(
    int SubmissionId,
    int AssignmentId,
    string StudentId,
    DateTimeOffset ReceivedAt
);

public record SubmissionGradedEvent(
    int SubmissionId,
    int AssignmentId,
    string StudentId,
    int Score,
    string Feedback,
    DateTimeOffset GradedAt
);

public record SubmissionAcceptedResponse(
    int SubmissionId,
    string Status,
    string StatusUrl,
    DateTimeOffset SubmittedAt
);

public record SubmissionStatusResponse(
    int SubmissionId,
    int AssignmentId,
    string StudentId,
    string Status,
    DateTimeOffset SubmittedAt
);

public record SubmissionNotification(
    int SubmissionId,
    int AssignmentId,
    string StudentId,
    int Score,
    string Status,
    string Feedback,
    DateTimeOffset GradedAt,
    DateTimeOffset NotifiedAt
);
