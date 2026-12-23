using System.Text;
using System.Text.Json;
using EduSubmit.Grpc;
using Grpc.Core;
using Grpc.Net.Client;

var gradingUrl = args.Length > 0 ? args[0] : "http://localhost:5101";
using var channel = GrpcChannel.ForAddress(gradingUrl);
var grading = new GradingService.GradingServiceClient(channel);

var answer = "gRPC dung hop dong .proto de tao client stub va server stub.";
var request = new GradeSubmissionRequest
{
    SubmissionId = 1001,
    AssignmentId = 1,
    StudentId = "SV001",
    AnswerText = answer
};

try
{
    var reply = await grading.GradeSubmissionAsync(
        request,
        deadline: DateTime.UtcNow.AddSeconds(3));

    Console.WriteLine(
        $"Goi truc tiep: submission={reply.SubmissionId}, score={reply.Score}, grader={reply.Grader}");

    var pbBytes = request.CalculateSize() + 5;
    var json = JsonSerializer.Serialize(new
    {
        submissionId = request.SubmissionId,
        assignmentId = request.AssignmentId,
        studentId = request.StudentId,
        answerText = request.AnswerText
    });
    var jsonBytes = Encoding.UTF8.GetByteCount(json);

    Console.WriteLine($"JSON {jsonBytes} byte | Protobuf {pbBytes} byte");
    Console.WriteLine($"Protobuf nho hon {(1 - (double)pbBytes / jsonBytes):P0}");

    var history = await grading.GetSubmissionHistoryAsync(
        new HistoryRequest { StudentId = "SV001" },
        deadline: DateTime.UtcNow.AddSeconds(3));
    Console.WriteLine($"Lich su SV001: {history.Records.Count} bai");
}
catch (RpcException ex)
{
    Console.WriteLine($"Loi RPC: {ex.StatusCode} - {ex.Status.Detail}");
}
