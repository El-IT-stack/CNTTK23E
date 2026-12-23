using EduSubmit.Grpc;
using Google.Protobuf;
using Grpc.Core;
using Grpc.Net.Client;
using System.Text;
using System.Text.Json;

var gradingUrl = args.Length > 0
    ? args[0] : "http://localhost:5101";

using var channel = GrpcChannel.ForAddress(gradingUrl);

var grading = new GradingService.GradingServiceClient(channel);

// BT1: Tra cuu lich su cham bai
if (args.Length > 1 && args[1] == "history")
{
    var studentId = args.Length > 2
        ? args[2] : "SV001";

    try
    {
        var historyReply = await grading.GetSubmissionHistoryAsync(
            new HistoryRequest
            {
                StudentId = studentId
            },
            deadline: DateTime.UtcNow.AddSeconds(3));

        Console.WriteLine($"Lich su cua {historyReply.StudentId}");
        Console.WriteLine($"So bai nop: {historyReply.Records.Count}");

        foreach (var record in historyReply.Records)
        {
            Console.WriteLine(
                $"Bai {record.SubmissionId}: {record.Score} diem");

            Console.WriteLine(
                $"Nhan xet: {record.Feedback}");

            Console.WriteLine(
                $"Thoi gian: {record.GradedAt}");
        }
    }
    catch (RpcException ex)
    {
        Console.WriteLine(
            $"Loi RPC: {ex.StatusCode} - {ex.Status.Detail}");
    }

    return;
}

// Buoc E7: Goi gRPC truc tiep
var answer = "gRPC dung hop dong .proto de tao client stub va server stub.";

var req = new GradeSubmissionRequest
{
    SubmissionId = 1001,
    AssignmentId = 1,
    StudentId = "SV001",
    AnswerText = answer
};

Console.WriteLine("(1) Goi gRPC truc tiep");

var reply = await grading.GradeSubmissionAsync(
    req,
    deadline: DateTime.UtcNow.AddSeconds(3));

Console.WriteLine("\n(2) Ket qua cham bai");
Console.WriteLine($"SubmissionId: {reply.SubmissionId}");
Console.WriteLine($"Score: {reply.Score}");
Console.WriteLine($"Feedback: {reply.Feedback}");
Console.WriteLine($"Grader: {reply.Grader}");

// Do kich thuoc JSON
var requestJson = JsonSerializer.Serialize(new
{
    submissionId = req.SubmissionId,
    assignmentId = req.AssignmentId,
    studentId = req.StudentId,
    answerText = req.AnswerText
});

var replyJson = JsonSerializer.Serialize(new
{
    submissionId = reply.SubmissionId,
    score = reply.Score,
    feedback = reply.Feedback,
    grader = reply.Grader
});

var requestJsonSize = Encoding.UTF8.GetByteCount(requestJson);
var replyJsonSize = Encoding.UTF8.GetByteCount(replyJson);

// Do kich thuoc Protobuf
var requestPbSize = req.CalculateSize() + 5;
var replyPbSize = reply.CalculateSize() + 5;

Console.WriteLine("\n(3) So kich thuoc noi dung goi tin");

Console.WriteLine(
    $"Yeu cau : JSON {requestJsonSize} | Protobuf {requestPbSize}");

Console.WriteLine(
    $"Phan hoi: JSON {replyJsonSize} | Protobuf {replyPbSize}");

Console.WriteLine(
    $"Tong    : JSON {requestJsonSize + replyJsonSize} | Protobuf {requestPbSize + replyPbSize}");

Console.WriteLine("\nProtobuf (hex):");
Console.WriteLine(Convert.ToHexString(req.ToByteArray()));