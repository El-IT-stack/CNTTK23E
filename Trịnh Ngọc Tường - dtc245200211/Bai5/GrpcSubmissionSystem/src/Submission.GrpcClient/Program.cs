using System.Text;
using System.Text.Json;
using EduSubmit.Grpc;
using Google.Protobuf;
using Grpc.Net.Client;
using Grpc.Core;

var gradingUrl = args.Length > 0
    ? args[0]
    : "http://localhost:5101";

using var channel = GrpcChannel.ForAddress(gradingUrl);
var grading = new GradingService.GradingServiceClient(channel);

var request = new GradeSubmissionRequest
{
    SubmissionId = 1001,
    AssignmentId = 1,
    StudentId = "SV001",
    AnswerText = "gRPC dung hop dong .proto de tao client stub va server stub."
};

var reply = await grading.GradeSubmissionAsync(
    request,
    deadline: DateTime.UtcNow.AddSeconds(3));

Console.WriteLine("Goi gRPC truc tiep");
Console.WriteLine($"SubmissionId: {reply.SubmissionId}");
Console.WriteLine($"Score: {reply.Score}");
Console.WriteLine($"Feedback: {reply.Feedback}");
Console.WriteLine($"Grader: {reply.Grader}");

var requestJson = JsonSerializer.Serialize(new
{
    submissionId = request.SubmissionId,
    assignmentId = request.AssignmentId,
    studentId = request.StudentId,
    answerText = request.AnswerText
});

var replyJson = JsonSerializer.Serialize(new
{
    submissionId = reply.SubmissionId,
    score = reply.Score,
    feedback = reply.Feedback,
    grader = reply.Grader
});

var requestJsonBytes = Encoding.UTF8.GetByteCount(requestJson);
var replyJsonBytes = Encoding.UTF8.GetByteCount(replyJson);

var requestProtobufBytes = request.CalculateSize() + 5;
var replyProtobufBytes = reply.CalculateSize() + 5;

Console.WriteLine();
Console.WriteLine("So kich thuoc thong diep");
Console.WriteLine(
    $"Yeu cau : JSON {requestJsonBytes} B | Protobuf {requestProtobufBytes} B");
Console.WriteLine(
    $"Phan hoi: JSON {replyJsonBytes} B | Protobuf {replyProtobufBytes} B");
Console.WriteLine(
    $"Tong    : JSON {requestJsonBytes + replyJsonBytes} B | " +
    $"Protobuf {requestProtobufBytes + replyProtobufBytes} B");

Console.WriteLine();
Console.WriteLine("Protobuf (hex):");
Console.WriteLine(Convert.ToHexString(request.ToByteArray()));

Console.WriteLine();
Console.WriteLine("BT1 - Lich su cham cua SV001");

var history = await grading.GetSubmissionHistoryAsync(
    new HistoryRequest { StudentId = "SV001" },
    deadline: DateTime.UtcNow.AddSeconds(3));

Console.WriteLine($"StudentId: {history.StudentId}");
Console.WriteLine($"So ban ghi: {history.Records.Count}");

foreach (var record in history.Records)
{
    Console.WriteLine(
        $"Bai {record.SubmissionId} | " +
        $"Bai tap {record.AssignmentId} | " +
        $"SV {record.StudentId} | " +
        $"Diem {record.Score} | " +
        $"Luc {record.GradedAt}");
}

Console.WriteLine();
Console.WriteLine("BT1 - Thu student_id rong");

try
{
    await grading.GetSubmissionHistoryAsync(
        new HistoryRequest { StudentId = "" },
        deadline: DateTime.UtcNow.AddSeconds(3));
}
catch (RpcException ex) when (ex.StatusCode == StatusCode.InvalidArgument)
{
    Console.WriteLine($"Loi RPC: {ex.StatusCode} - {ex.Status.Detail}");
}