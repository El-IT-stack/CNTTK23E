using System.Text;
using System.Text.Json;
using EduSubmit.Grpc;
using Google.Protobuf;
using Grpc.Core;
using Grpc.Net.Client;

var gradingUrl = args.Length > 0 ? args[0] : "http://localhost:5101";
var answer = "gRPC dung hop dong .proto de tao client stub va server stub.";

// (1) Gọi gRPC trực tiếp tới dịch vụ chấm
using var channel = GrpcChannel.ForAddress(gradingUrl);
var grading = new GradingService.GradingServiceClient(channel);

var req = new GradeSubmissionRequest
{
    SubmissionId = 1001,
    AssignmentId = 1,
    StudentId = "SV001",
    AnswerText = answer
};

var reply = await grading.GradeSubmissionAsync(req, deadline: DateTime.UtcNow.AddSeconds(10));
Console.WriteLine($"(1) Goi gRPC truc tiep toi {gradingUrl}");
Console.WriteLine($"    Bai {reply.SubmissionId}: {reply.Score} diem - {reply.Feedback} (cham boi {reply.Grader})");

// (2) Đo kích thước: cùng nội dung, JSON và Protobuf
var jsonRequest = JsonSerializer.Serialize(new
{
    submissionId = req.SubmissionId,
    assignmentId = req.AssignmentId,
    studentId = req.StudentId,
    answerText = req.AnswerText
});
var jsonReply = JsonSerializer.Serialize(new
{
    submissionId = reply.SubmissionId,
    score = reply.Score,
    feedback = reply.Feedback,
    grader = reply.Grader
});

var jsReq = Encoding.UTF8.GetByteCount(jsonRequest);
var jsRep = Encoding.UTF8.GetByteCount(jsonReply);
var pbReq = req.CalculateSize() + 5;
var pbRep = reply.CalculateSize() + 5;

Console.WriteLine("(2) So kich thuoc noi dung goi tin");
Console.WriteLine($"    Yeu cau  : JSON {jsReq} | Protobuf {pbReq}");
Console.WriteLine($"    Phan hoi : JSON {jsRep} | Protobuf {pbRep}");
Console.WriteLine($"    Tong     : JSON {jsReq + jsRep} | Protobuf {pbReq + pbRep}");
Console.WriteLine($"    Protobuf (hex): {Convert.ToHexString(req.ToByteArray())[..30]}...");

// (3) BT1: lịch sử chấm của SV001
var history = await grading.GetSubmissionHistoryAsync(new HistoryRequest { StudentId = "SV001" });
Console.WriteLine($"(3) BT1 - Lich su cham cua {history.StudentId}: {history.Records.Count} bai");
foreach (var r in history.Records)
{
    Console.WriteLine($"    Bai {r.SubmissionId} (bai tap {r.AssignmentId}): {r.Score} diem luc {r.GradedAt}");
}

// (4) BT1: student_id rỗng thì bị từ chối
try
{
    await grading.GetSubmissionHistoryAsync(new HistoryRequest { StudentId = "" });
}
catch (RpcException ex)
{
    Console.WriteLine($"(4) BT1 - student_id rong -> Loi RPC: {ex.StatusCode} - {ex.Status.Detail}");
}