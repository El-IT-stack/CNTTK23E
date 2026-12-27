// Hop dong dung chung cho JOB cham bai (Bai 6) va SU KIEN cham xong (Bai 7)
namespace EduSubmit.Contracts;

public static class MessagingNames
{
    // Bai 6: hang doi cong viec (mot job -> dung mot worker)
    public const string GradingQueue = "edusubmit.grading.jobs";

    // Bai 7: exchange su kien (mot su kien -> moi hang doi da bind)
    public const string SubmissionEventsExchange = "edusubmit.submission.events";
    public const string SubmissionReceivedRoutingKey = "submission.received";
    public const string SubmissionGradedRoutingKey = "submission.graded";

    // Hang doi rieng cua dich vu thong bao
    public const string NotificationQueue = "edusubmit.notifications.submission-graded";

    // Hang doi rieng cua dich vu thong ke (BT1 cong diem)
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

// Su kien = "Bai nop X da duoc tiep nhan" (phat tu Submission.Api cho Analytics.Worker)
public sealed record SubmissionReceivedEvent(
    int SubmissionId,
    int AssignmentId,
    string StudentId,
    DateTimeOffset ReceivedAt);

// Su kien = "Bai nop X da duoc cham xong" - du du lieu de ben nhan phan ung khong phai hoi lai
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

// Notification.Api day ban nay xuong may khach qua SignalR
public sealed record SubmissionNotification(
    int SubmissionId,
    string StudentId,
    int Score,
    string Status,
    DateTimeOffset GradedAt);
