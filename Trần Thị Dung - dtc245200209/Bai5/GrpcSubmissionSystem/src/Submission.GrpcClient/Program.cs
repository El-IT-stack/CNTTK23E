using System.Text;
using System.Text.Json;
using EduSubmit.Grpc;
using Google.Protobuf;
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

Console.WriteLine($"(1) Goi truc tiep Grading.GrpcService tai {gradingUrl}");
var reply = await grading.GradeSubmissionAsync(req, deadline: DateTime.UtcNow.AddSeconds(3));
Console.WriteLine($"  SubmissionId : {reply.SubmissionId}");
Console.WriteLine($"  Score        : {reply.Score}");
Console.WriteLine($"  Feedback     : {reply.Feedback}");
Console.WriteLine($"  Grader       : {reply.Grader}");

// (2) Do kich thuoc JSON vs Protobuf (5 byte khung gRPC + noi dung Protobuf)
var jsonOptions = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

var reqJson = JsonSerializer.Serialize(new
{
    submissionId = req.SubmissionId,
    assignmentId = req.AssignmentId,
    studentId = req.StudentId,
    answerText = req.AnswerText
}, jsonOptions);
var reqJsonBytes = Encoding.UTF8.GetByteCount(reqJson);
var reqPbBytes = req.CalculateSize() + 5;

var replyJson = JsonSerializer.Serialize(new
{
    submissionId = reply.SubmissionId,
    score = reply.Score,
    feedback = reply.Feedback,
    grader = reply.Grader
}, jsonOptions);
var replyJsonBytes = Encoding.UTF8.GetByteCount(replyJson);
var replyPbBytes = reply.CalculateSize() + 5;

var totalJson = reqJsonBytes + replyJsonBytes;
var totalPb = reqPbBytes + replyPbBytes;

Console.WriteLine();
Console.WriteLine("(2) So kich thuoc noi dung goi tin (byte)");
Console.WriteLine($"  Yeu cau  : JSON {reqJsonBytes,3} B | Protobuf {reqPbBytes,3} B ({reqPbBytes * 100 / reqJsonBytes}%)");
Console.WriteLine($"  Phan hoi : JSON {replyJsonBytes,3} B | Protobuf {replyPbBytes,3} B ({replyPbBytes * 100 / replyJsonBytes}%)");
Console.WriteLine($"  Tong     : JSON {totalJson,3} B | Protobuf {totalPb,3} B ({totalPb * 100 / totalJson}%)");
var hex = Convert.ToHexString(req.ToByteArray());
Console.WriteLine($"  Protobuf (hex): {hex[..Math.Min(40, hex.Length)]}...");

// (3) BT1: Goi GetSubmissionHistory truc tiep
Console.WriteLine();
Console.WriteLine("(3) BT1 - Lich su cham bai cua SV001");
var history = await grading.GetSubmissionHistoryAsync(
    new HistoryRequest { StudentId = "SV001" },
    deadline: DateTime.UtcNow.AddSeconds(3));
foreach (var item in history.Items)
{
    Console.WriteLine($"  #{item.SubmissionId}: {item.Score} diem - {item.Grader}");
}
