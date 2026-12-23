namespace EduSubmit.Contracts;

public static class MessagingNames
{
    // Bài 6: hàng đợi CÔNG VIỆC (một job -> đúng một worker)
    public const string GradingQueue = "edusubmit.grading.jobs";

    // Bài 7: exchange SỰ KIỆN (một sự kiện -> mọi hàng đợi đã bind)
    public const string SubmissionEventsExchange = "edusubmit.submission.events";
    public const string SubmissionGradedRoutingKey = "submission.graded";

    // Hàng đợi RIÊNG của dịch vụ thông báo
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

public sealed record SubmissionNotification(
    int SubmissionId,
    string StudentId,
    int Score,
    string Status,
    DateTimeOffset GradedAt);