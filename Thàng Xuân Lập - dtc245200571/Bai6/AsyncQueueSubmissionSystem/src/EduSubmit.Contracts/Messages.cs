namespace EduSubmit.Contracts;

/// <summary>
/// Khai báo tên hàng đợi RabbitMQ dùng chung giữa Submission.Api và Grading.Worker.
/// </summary>
public static class MessagingNames
{
    public const string GradingQueue = "edusubmit.grading.jobs";
}

/// <summary>
/// Dữ liệu máy khách gửi lên API khi nộp bài (hỗ trợ Priority mặc định = 1 cho BT1).
/// </summary>
public sealed record SubmitAssignmentRequest(
    int AssignmentId,
    string StudentId,
    string AnswerText,
    int Priority = 1);

/// <summary>
/// Thông điệp công việc chấm bài gửi qua RabbitMQ tới Grading.Worker.
/// </summary>
public sealed record GradingJobMessage(
    int SubmissionId,
    int AssignmentId,
    string StudentId,
    string AnswerText,
    DateTimeOffset SubmittedAt,
    int Priority = 1);

/// <summary>
/// Phản hồi HTTP 202 Accepted khi API đã tiếp nhận và đưa bài vào hàng đợi.
/// </summary>
public sealed record SubmissionAcceptedResponse(
    int SubmissionId,
    string Status,
    string StatusUrl);

/// <summary>
/// Phản hồi HTTP 200 OK khi tra cứu trạng thái bài nộp.
/// </summary>
public sealed record SubmissionStatusResponse(
    int SubmissionId,
    string Status);
