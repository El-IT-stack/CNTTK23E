using System.Text.Json;
using EduSubmit.Grpc;
using Grpc.Net.Client;

AppContext.SetSwitch("System.Net.Http.SocketsHttpHandler.Http2UnencryptedSupport", true);

var gradingUrl = args.Length > 0 ? args[0] : "http://localhost:5101";
var answer = args.Length > 1
    ? args[1]
    : "gRPC dung hop dong .proto de tao client stub va server stub.";

using var channel = GrpcChannel.ForAddress(gradingUrl);
var grading = new GradingService.GradingServiceClient(channel);
var request = new GradeSubmissionRequest
{
    SubmissionId = 1001,
    AssignmentId = 1,
    StudentId = "SV001",
    AnswerText = answer
};

var reply = await grading.GradeSubmissionAsync(
    request,
    deadline: DateTime.UtcNow.AddSeconds(3));

Console.WriteLine($"GradeSubmission: {reply.SubmissionId} -> {reply.Score} diem");
Console.WriteLine($"Feedback: {reply.Feedback}");

var json = JsonSerializer.Serialize(new
{
    submissionId = request.SubmissionId,
    assignmentId = request.AssignmentId,
    studentId = request.StudentId,
    answerText = request.AnswerText
});
var jsonBytes = JsonSerializer.SerializeToUtf8Bytes(new
{
    submissionId = request.SubmissionId,
    assignmentId = request.AssignmentId,
    studentId = request.StudentId,
    answerText = request.AnswerText
});
var protobufBytes = request.CalculateSize() + 5;

Console.WriteLine($"Yeu cau: JSON {jsonBytes.Length} | Protobuf {protobufBytes}");
Console.WriteLine($"JSON: {json}");

var history = await grading.GetSubmissionHistoryAsync(
    new HistoryRequest { StudentId = request.StudentId },
    deadline: DateTime.UtcNow.AddSeconds(3));

Console.WriteLine($"GetSubmissionHistory({history.StudentId}): {history.Records.Count} ban ghi");
foreach (var record in history.Records)
{
    Console.WriteLine(
        $"  bai {record.SubmissionId}: {record.Score} diem luc {record.GradedAt}");
}
