using System.Text;
using System.Text.Json;
using EduSubmit.Grpc;
using Grpc.Core;
using Grpc.Net.Client;

var gradingUrl = args.Length > 0 ? args[0] : "http://localhost:5101";

using var channel = GrpcChannel.ForAddress(gradingUrl);
var grading = new GradingService.GradingServiceClient(channel);

// 1. Gọi trực tiếp thủ tục GradeSubmission qua gRPC
var answer = "gRPC dung hop dong .proto de tao client stub va server stub.";
var req = new GradeSubmissionRequest
{
    SubmissionId = 1001,
    AssignmentId = 1,
    StudentId = "SV001",
    AnswerText = answer
};

var reply = await grading.GradeSubmissionAsync(req, deadline: DateTime.UtcNow.AddSeconds(3));
Console.WriteLine($"Ket qua cham: bai {reply.SubmissionId} -> {reply.Score} diem ({reply.Grader})");
Console.WriteLine($"Nhan xet: {reply.Feedback}");
Console.WriteLine();

// 2. Đo kích thước nội dung gói tin: JSON vs Protobuf (gRPC cộng 5 byte khung tiêu đề)
var pbReqBytes = req.CalculateSize() + 5;
var jsReqBytes = Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(new
{
    submissionId = req.SubmissionId,
    assignmentId = req.AssignmentId,
    studentId = req.StudentId,
    answerText = req.AnswerText
}));

var pbRepBytes = reply.CalculateSize() + 5;
var jsRepBytes = Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(new
{
    submissionId = reply.SubmissionId,
    score = reply.Score,
    feedback = reply.Feedback,
    grader = reply.Grader
}));

Console.WriteLine("=== So kich thuoc noi dung goi tin (byte) ===");
Console.WriteLine($"Yeu cau : JSON {jsReqBytes} B | Protobuf {pbReqBytes} B");
Console.WriteLine($"Phan hoi: JSON {jsRepBytes} B | Protobuf {pbRepBytes} B");
Console.WriteLine($"Tong    : JSON {jsReqBytes + jsRepBytes} B | Protobuf {pbReqBytes + pbRepBytes} B");

var rawHex = Convert.ToHexString(Google.Protobuf.MessageExtensions.ToByteArray(req));
Console.WriteLine($"Protobuf (hex): {rawHex[..Math.Min(32, rawHex.Length)]}...");
Console.WriteLine();

// 3. Kiểm tra BT1: gọi GetSubmissionHistory lấy lịch sử chấm bài của SV001
Console.WriteLine("=== Lich su cham bai (BT1 - GetSubmissionHistory) ===");
var history = await grading.GetSubmissionHistoryAsync(new HistoryRequest { StudentId = "SV001" });
foreach (var r in history.Records)
{
    Console.WriteLine($"- Bai {r.SubmissionId} (BT {r.AssignmentId}): {r.Score} diem | {r.GradedAt}");
}

// Thử gửi student_id rỗng để kiểm tra mã lỗi InvalidArgument
try
{
    await grading.GetSubmissionHistoryAsync(new HistoryRequest { StudentId = "" });
}
catch (RpcException ex) when (ex.StatusCode == StatusCode.InvalidArgument)
{
    Console.WriteLine($"Kiem tra loi student_id rong -> {ex.StatusCode}: {ex.Status.Detail}");
}