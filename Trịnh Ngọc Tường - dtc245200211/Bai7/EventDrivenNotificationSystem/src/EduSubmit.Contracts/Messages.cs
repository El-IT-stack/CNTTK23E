namespace EduSubmit.Contracts;

public static class MessagingNames
{
    // Hàng đợi công việc: mỗi job được một worker xử lý.
    public const string GradingQueue =
        "edusubmit.grading.jobs";

    // Exchange sự kiện: phân phối đến các hàng đợi đã đăng ký.
    public const string SubmissionEventsExchange =
        "edusubmit.submission.events";

    public const string SubmissionGradedRoutingKey =
        "submission.graded";

    // Hàng đợi riêng của dịch vụ thông báo.
    public const string NotificationQueue =
        "edusubmit.notifications.submission-graded";

    public const string SubmissionReceivedRoutingKey =
    "submission.received";

    public const string AnalyticsQueue =
        "edusubmit.analytics.submission-events";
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

public sealed record SubmissionNotification(
    int SubmissionId,
    string StudentId,
    int Score,
    string Status,
    DateTimeOffset GradedAt);

public sealed record SubmissionReceivedEvent(
    int SubmissionId,
    int AssignmentId,
    string StudentId,
    DateTimeOffset ReceivedAt);