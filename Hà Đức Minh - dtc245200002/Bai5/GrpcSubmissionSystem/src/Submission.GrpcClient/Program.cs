
using System.Text;
using System.Text.Json;
using EduSubmit.Grpc;
using Grpc.Core;
using Grpc.Net.Client;

var gradingUrl = "http://localhost:5101";

var answer = "gRPC dung hop dong .proto de tao client stub va server stub.";

using var channel = GrpcChannel.ForAddress(gradingUrl);
var grading = new GradingService.GradingServiceClient(channel);

var req = new GradeSubmissionRequest
{
    SubmissionId = 1001,
    AssignmentId = 1,
    StudentId = "SV001",
    AnswerText = answer
};

// 1. Gọi gRPC trực tiếp để chấm bài.
var reply = await grading.GradeSubmissionAsync(req);

Console.WriteLine("=== KET QUA GOI GRPC TRUC TIEP ===");
Console.WriteLine($"SubmissionId: {reply.SubmissionId}");
Console.WriteLine($"Score: {reply.Score}");
Console.WriteLine($"Feedback: {reply.Feedback}");
Console.WriteLine($"Grader: {reply.Grader}");

// 2. Đo kích thước request và response JSON.
var jsonRequest = JsonSerializer.Serialize(new
{
    submissionId = 1001,
    assignmentId = 1,
    studentId = "SV001",
    answerText = answer
});

var jsonReply = JsonSerializer.Serialize(new
{
    submissionId = reply.SubmissionId,
    score = reply.Score,
    feedback = reply.Feedback,
    grader = reply.Grader
});

// 3. Đo kích thước Protobuf.
var protobufRequestBytes = req.CalculateSize() + 5;
var protobufReplyBytes = reply.CalculateSize() + 5;

var jsonRequestBytes = Encoding.UTF8.GetByteCount(jsonRequest);
var jsonReplyBytes = Encoding.UTF8.GetByteCount(jsonReply);

Console.WriteLine();
Console.WriteLine("=== SO SANH KICH THUOC DU LIEU ===");
Console.WriteLine($"Request JSON:     {jsonRequestBytes} bytes");
Console.WriteLine($"Request Protobuf: {protobufRequestBytes} bytes");
Console.WriteLine($"Reply JSON:       {jsonReplyBytes} bytes");
Console.WriteLine($"Reply Protobuf:   {protobufReplyBytes} bytes");
Console.WriteLine($"Tong JSON:        {jsonRequestBytes + jsonReplyBytes} bytes");
Console.WriteLine($"Tong Protobuf:    {protobufRequestBytes + protobufReplyBytes} bytes");

// 4. Truy vấn lịch sử của SV001.
Console.WriteLine();
Console.WriteLine("=== LICH SU CHAM BAI SV001 ===");

var history = await grading.GetSubmissionHistoryAsync(
    new HistoryRequest { StudentId = "SV001" });

Console.WriteLine($"StudentId: {history.StudentId}");
Console.WriteLine($"So bai da cham: {history.Records.Count}");

foreach (var record in history.Records)
{
    Console.WriteLine(
        $"SubmissionId: {record.SubmissionId} | " +
        $"AssignmentId: {record.AssignmentId} | " +
        $"Score: {record.Score} | " +
        $"Feedback: {record.Feedback} | " +
        $"GradedAt: {record.GradedAt}");
}

// 5. Kiểm tra student_id rỗng.
Console.WriteLine();
Console.WriteLine("=== KIEM TRA student_id RONG ===");

try
{
    await grading.GetSubmissionHistoryAsync(
        new HistoryRequest { StudentId = "" });

    Console.WriteLine("LOI: Server khong tu choi student_id rong.");
}
catch (RpcException ex)
{
    Console.WriteLine($"StatusCode: {ex.StatusCode}");
    Console.WriteLine($"Detail: {ex.Status.Detail}");
}
