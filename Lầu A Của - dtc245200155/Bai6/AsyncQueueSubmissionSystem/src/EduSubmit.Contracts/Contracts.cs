using System.Text.Json.Serialization;

namespace EduSubmit.Contracts;

/// <summary>
/// Tên các tài nguyên RabbitMQ dùng chung giữa Producer (API) và Consumer (Worker).
/// </summary>
public static class MessagingNames
{
    public const string GradingJobsQueue = "edusubmit.grading.jobs";
}

/// <summary>
/// Trạng thái xử lý của một bài nộp trong hệ thống EduSubmit.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum SubmissionStatus
{
    Processing,
    Graded,
    Failed
}

/// <summary>
/// Dữ liệu sinh viên gửi lên API khi nộp bài (kèm Priority mặc định = 1 theo BT1).
/// </summary>
public sealed record SubmitAssignmentRequest(
    string StudentId,
    string AssignmentId,
    string? AnswerText = null,
    int Priority = 1);

/// <summary>
/// Hợp đồng thông điệp đẩy vào hàng đợi RabbitMQ để Worker chấm bài.
/// Dùng chung giữa Submission.Api và Grading.Worker.
/// </summary>
public sealed record GradingJobMessage(
    Guid SubmissionId,
    string StudentId,
    string AssignmentId,
    string AnswerText,
    DateTimeOffset SubmittedAt,
    int Priority = 1);

/// <summary>
/// Kết quả chấm bài do Worker tạo ra.
/// </summary>
public sealed record GradingResult(
    Guid SubmissionId,
    double Score,
    string Feedback,
    string GradedBy,
    DateTimeOffset GradedAt);

/// <summary>
/// Phản hồi HTTP 202 Accepted khi API tiếp nhận bài nộp thành công.
/// </summary>
public sealed record SubmissionAcceptedResponse(
    Guid SubmissionId,
    SubmissionStatus Status,
    int Priority,
    string StatusUrl,
    DateTimeOffset SubmittedAt);

/// <summary>
/// Bản ghi lưu trạng thái bài nộp để tra cứu qua GET /api/submissions/{id}.
/// </summary>
public sealed record SubmissionRecord(
    Guid SubmissionId,
    string StudentId,
    string AssignmentId,
    string AnswerText,
    int Priority,
    SubmissionStatus Status,
    DateTimeOffset SubmittedAt,
    double? Score = null,
    string? Feedback = null,
    string? GradedBy = null,
    DateTimeOffset? GradedAt = null);

/// <summary>
/// Cấu hình kết nối RabbitMQ dùng chung.
/// </summary>
public sealed class RabbitMqOptions
{
    public const string SectionName = "RabbitMQ";

    public string HostName { get; set; } = "localhost";
    public int Port { get; set; } = 5672;
    public string UserName { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string VirtualHost { get; set; } = "/";
    public ushort PrefetchCount { get; set; } = 1;
}
