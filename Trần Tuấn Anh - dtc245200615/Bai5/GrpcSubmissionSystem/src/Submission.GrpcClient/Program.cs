using System.Text;
using System.Text.Json;
using EduSubmit.Grpc;
using Grpc.Net.Client;

var gradingUrl = args.Length > 0 ? args[0] : "http://localhost:5101";
const string studentId = "SV001";
const int assignmentId = 1;
const int submissionId = 9001;
const string answerText = "gRPC dung hop dong .proto de tao client stub sinh ma tu dong";

using var channel = GrpcChannel.ForAddress(gradingUrl);
var grading = new GradingService.GradingServiceClient(channel);
var request = new GradeSubmissionRequest
{
    SubmissionId = submissionId,
    AssignmentId = assignmentId,
    StudentId = studentId,
    AnswerText = answerText
};

var reply = await grading.GradeSubmissionAsync(
    request,
    deadline: DateTime.UtcNow.AddSeconds(3));
Console.WriteLine($"gRPC GradeSubmission: {reply.SubmissionId} -> {reply.Score} diem ({reply.Grader})");
Console.WriteLine(reply.Feedback);

var history = await grading.GetSubmissionHistoryAsync(
    new HistoryRequest { StudentId = studentId },
    deadline: DateTime.UtcNow.AddSeconds(3));
Console.WriteLine($"BT1 GetSubmissionHistory({studentId}): {history.Records.Count} bai");
foreach (var record in history.Records)
{
    Console.WriteLine($"  #{record.SubmissionId}, bai {record.AssignmentId}, {record.Score} diem, luc {record.GradedAt}");
}

var jsonRequest = JsonSerializer.Serialize(new
{
    submissionId,
    assignmentId,
    studentId,
    answerText
});
var jsonReply = JsonSerializer.Serialize(new
{
    submissionId = reply.SubmissionId,
    score = reply.Score,
    feedback = reply.Feedback,
    grader = reply.Grader
});
var jsonRequestBytes = Encoding.UTF8.GetByteCount(jsonRequest);
var protobufRequestBytes = request.CalculateSize() + 5;
var jsonReplyBytes = Encoding.UTF8.GetByteCount(jsonReply);
var protobufReplyBytes = reply.CalculateSize() + 5;

Console.WriteLine("So kich thuoc noi dung goi tin (khong tinh HTTP headers):");
Console.WriteLine($"Yeu cau  : JSON {jsonRequestBytes} B | Protobuf {protobufRequestBytes} B");
Console.WriteLine($"Phan hoi : JSON {jsonReplyBytes} B | Protobuf {protobufReplyBytes} B");
