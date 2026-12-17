using System.Text;
using System.Text.Json;
using EduSubmit.Grpc;
using Google.Protobuf;
using Grpc.Core;
using Grpc.Net.Client;

var gradingUrl = args.Length > 0 ? args[0] : "http://localhost:5101";
using var channel = GrpcChannel.ForAddress(gradingUrl);
var grading = new GradingService.GradingServiceClient(channel);

var request = new GradeSubmissionRequest
{
    SubmissionId = 1001,
    AssignmentId = 1,
    StudentId = "SV001",
    AnswerText = "gRPC dung hop dong .proto de tao client stub va server stub."
};
var reply = await grading.GradeSubmissionAsync(request, deadline: Soon());
Console.WriteLine($"Bai {reply.SubmissionId}: {reply.Score} diem - {reply.Feedback} ({reply.Grader})");

var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);
var requestJson = MeasureJson(new { request.SubmissionId, request.AssignmentId, request.StudentId, request.AnswerText });
var replyJson = MeasureJson(new { reply.SubmissionId, reply.Score, reply.Feedback, reply.Grader });
var requestProtobuf = request.CalculateSize() + 5;
var replyProtobuf = reply.CalculateSize() + 5;
Console.WriteLine($"Yeu cau  : JSON {requestJson,3} | Protobuf {requestProtobuf,3}");
Console.WriteLine($"Phan hoi : JSON {replyJson,3} | Protobuf {replyProtobuf,3}");
Console.WriteLine($"Tong     : JSON {requestJson + replyJson,3} | Protobuf {requestProtobuf + replyProtobuf,3}");
Console.WriteLine($"Protobuf (hex): {Convert.ToHexString(request.ToByteArray())}");

var history = await grading.GetSubmissionHistoryAsync(
    new HistoryRequest { StudentId = request.StudentId }, deadline: Soon());
Console.WriteLine($"Lich su cua {history.StudentId}:");
foreach (var record in history.Records)
    Console.WriteLine($"Bai {record.SubmissionId}: {record.Score} diem luc {record.GradedAt}");

try
{
    await grading.GetSubmissionHistoryAsync(new HistoryRequest(), deadline: Soon());
    throw new InvalidOperationException("Thieu student_id phai tra InvalidArgument.");
}
catch (RpcException ex) when (ex.StatusCode == StatusCode.InvalidArgument)
{
    Console.WriteLine($"History thieu student_id -> {ex.StatusCode}: {ex.Status.Detail}");
}

int MeasureJson<T>(T value) => Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(value, jsonOptions));
static DateTime Soon() => DateTime.UtcNow.AddSeconds(3);
