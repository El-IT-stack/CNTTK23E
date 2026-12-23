using System.Text;
using System.Text.Json;
using EduSubmit.Grpc;
using Google.Protobuf;
using Grpc.Core;
using Grpc.Net.Client;

var gradingUrl = args.Length > 0 ? args[0] : "http://localhost:5101";
using var channel = GrpcChannel.ForAddress(gradingUrl);
var grading = new GradingService.GradingServiceClient(channel);

var answer = "gRPC dung hop dong .proto de tao client stub va server stub.";
var req = new GradeSubmissionRequest
{
    SubmissionId = 1001,
    AssignmentId = 1,
    StudentId = "SV001",
    AnswerText = answer
};

var reply = await grading.GradeSubmissionAsync(req);

var pbReq = req.CalculateSize() + 5;
var pbReply = reply.CalculateSize() + 5;

var jsReq = Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(new
{
    submissionId = req.SubmissionId,
    assignmentId = req.AssignmentId,
    studentId = req.StudentId,
    answerText = req.AnswerText
}));
var jsReply = Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(new
{
    submissionId = reply.SubmissionId,
    score = reply.Score,
    feedback = reply.Feedback,
    grader = reply.Grader
}));

Console.WriteLine("(3) So kich thuoc noi dung goi tin");
Console.WriteLine($"Yeu cau  : JSON {jsReq,4} | Protobuf {pbReq,4}");
Console.WriteLine($"Phan hoi : JSON {jsReply,4} | Protobuf {pbReply,4}");
Console.WriteLine($"Tong     : JSON {jsReq + jsReply,4} | Protobuf {pbReq + pbReply,4}");

var hex = BitConverter.ToString(req.ToByteArray()).Replace("-", "");
Console.WriteLine($"\nProtobuf (hex):\n{hex}");

Console.WriteLine("\n--- BT1: GetSubmissionHistory ---");
var history = await grading.GetSubmissionHistoryAsync(new HistoryRequest { StudentId = "SV001" });
Console.WriteLine($"Lich su cua {history.StudentId}: {history.Records.Count} bai nop");
foreach (var r in history.Records)
{
    Console.WriteLine($"- Bai {r.SubmissionId}: {r.Score} diem ({r.GradedAt})");
}

try
{
    await grading.GetSubmissionHistoryAsync(new HistoryRequest { StudentId = "" });
}
catch (RpcException ex)
{
    Console.WriteLine($"student_id rong -> {ex.StatusCode}: {ex.Status.Detail}");
}