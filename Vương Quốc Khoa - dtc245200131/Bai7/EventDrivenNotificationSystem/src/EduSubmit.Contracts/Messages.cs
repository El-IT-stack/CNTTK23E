// ===== Mã nguồn 7.8: hợp đồng dùng chung cho JOB chấm bài (Bài 6) và SỰ KIỆN chấm xong (Bài 7) =====
// Thứ tự viết: tên kênh -> thông điệp job -> sự kiện kết quả -> DTO phản hồi.
namespace EduSubmit.Contracts;

public static class MessagingNames
{
    // Bài 6: hàng đợi CÔNG VIỆC (một job -> đúng một worker)
    public const string GradingQueue = "edusubmit.grading.jobs";

    // Bài 7: exchange SỰ KIỆN (một sự kiện -> mọi hàng đợi đã bind)
    public const string SubmissionEventsExchange = "edusubmit.submission.events";
    public const string SubmissionReceivedRoutingKey = "submission.received"; // BT1
    public const string SubmissionGradedRoutingKey = "submission.graded";

    // Hàng đợi RIÊNG của dịch vụ thông báo (dịch vụ khác tạo hàng đợi khác)
    public const string NotificationQueue = "edusubmit.notifications.submission-graded";

    // BT1: Hàng đợi RIÊNG của dịch vụ thống kê (Analytics.Worker)
    public const string AnalyticsQueue = "edusubmit.analytics.submission-events";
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

// BT1: Sự kiện "Bài nộp X đã được tiếp nhận"
public sealed record SubmissionReceivedEvent(
    int SubmissionId,
    int AssignmentId,
    string StudentId,
    DateTimeOffset ReceivedAt);

// Sự kiện = "Bài nộp X đã được chấm xong" – đủ dữ liệu để bên nhận phản ứng mà không phải hỏi lại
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

// Notification.Api đẩy bản này xuống máy khách qua SignalR
public sealed record SubmissionNotification(
    int SubmissionId,
    string StudentId,
    int Score,
    string Status,
    DateTimeOffset GradedAt);
