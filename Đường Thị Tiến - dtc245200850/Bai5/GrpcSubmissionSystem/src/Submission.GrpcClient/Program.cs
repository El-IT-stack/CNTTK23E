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

// do: 5 byte khung gRPC + noi dung Protobuf
var pb = req.CalculateSize() + 5;
var js = Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(new
{
    submissionId = req.SubmissionId,
    assignmentId = req.AssignmentId,
    studentId = req.StudentId,
    answerText = req.AnswerText
}));

var pbReply = reply.CalculateSize() + 5;
var jsReply = Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(new
{
    submissionId = reply.SubmissionId,
    score = reply.Score,
    feedback = reply.Feedback,
    grader = reply.Grader
}));

Console.WriteLine("(3) So kich thuoc noi dung goi tin");
Console.WriteLine($"Yeu cau : JSON {js} | Protobuf {pb}");
Console.WriteLine($"Phan hoi : JSON {jsReply} | Protobuf {pbReply}");
Console.WriteLine($"Tong     : JSON {js + jsReply} | Protobuf {pb + pbReply}");
Console.WriteLine();
Console.WriteLine("Protobuf (hex):");
Console.WriteLine(Convert.ToHexString(req.ToByteArray()));

// BT1: cham them 1 bai roi goi GetSubmissionHistory
await grading.GradeSubmissionAsync(new GradeSubmissionRequest
{
    SubmissionId = 1003,
    AssignmentId = 1,
    StudentId = "SV001",
    AnswerText = "gRPC su dung HTTP/2 va Protocol Buffers giup dong goi nhi phan gon nhe, kiem tra kieu luc bien dich."
});

var history = await grading.GetSubmissionHistoryAsync(
    new HistoryRequest { StudentId = "SV001" });
Console.WriteLine();
Console.Write($"BT1 - GetSubmissionHistory({history.StudentId}): ");
Console.Write(string.Join(" . ", history.Records.Select(r => $"bai {r.SubmissionId}: {r.Score} diem")));

try
{
    await grading.GetSubmissionHistoryAsync(new HistoryRequest { StudentId = "" });
}
catch (RpcException ex)
{
    Console.WriteLine($" . student_id rong -> {ex.StatusCode}");
}
