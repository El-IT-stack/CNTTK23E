using System.Text;
using System.Text.Json;
using EduSubmit.Grpc;
using Google.Protobuf;
using Grpc.Core;
using Grpc.Net.Client;

var gradingUrl = args.Length > 0 ? args[0] : "http://localhost:5101";
var studentId = args.Length > 1 ? args[1] : "SV001";
using var channel = GrpcChannel.ForAddress(gradingUrl);
var grading = new GradingService.GradingServiceClient(channel);
try
{
    if (args.Length > 2 && args[2] == "history")
    {
        var history = await grading.GetSubmissionHistoryAsync(new HistoryRequest { StudentId = studentId },
            deadline: DateTime.UtcNow.AddSeconds(3));
        Console.WriteLine($"Lich su {history.StudentId}: {history.Records.Count} bai");
        foreach (var record in history.Records)
            Console.WriteLine($"Bai {record.SubmissionId}: {record.Score} diem, {record.GradedAt}");
        return;
    }
    var request = new GradeSubmissionRequest
    {
        SubmissionId = 1001, AssignmentId = 1, StudentId = studentId,
        AnswerText = "gRPC dung hop dong .proto de tao client stub va server stub."
    };
    var reply = await grading.GradeSubmissionAsync(request, deadline: DateTime.UtcNow.AddSeconds(3));
    Console.WriteLine($"gRPC truc tiep: bai {reply.SubmissionId}, {reply.Score} diem, {reply.Grader}");
    Console.WriteLine(reply.Feedback);
    var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    var jsonRequest = JsonSerializer.SerializeToUtf8Bytes(new
    {
        request.SubmissionId, request.AssignmentId, request.StudentId, request.AnswerText
    }, options).Length;
    var jsonReply = JsonSerializer.SerializeToUtf8Bytes(new
    {
        reply.SubmissionId, reply.Score, reply.Feedback, reply.Grader
    }, options).Length;
    var protobufRequest = request.CalculateSize() + 5;
    var protobufReply = reply.CalculateSize() + 5;
    Console.WriteLine($"Yeu cau: JSON {jsonRequest} byte | Protobuf + khung {protobufRequest} byte");
    Console.WriteLine($"Phan hoi: JSON {jsonReply} byte | Protobuf + khung {protobufReply} byte");
    Console.WriteLine($"Tong: JSON {jsonRequest + jsonReply} byte | Protobuf + khung {protobufRequest + protobufReply} byte");
    Console.WriteLine($"Protobuf yeu cau (hex): {Convert.ToHexString(request.ToByteArray())}");
    var latestHistory = await grading.GetSubmissionHistoryAsync(new HistoryRequest { StudentId = studentId },
        deadline: DateTime.UtcNow.AddSeconds(3));
    Console.WriteLine($"GetSubmissionHistory({studentId}): {latestHistory.Records.Count} bai");
}
catch (RpcException exception)
{
    Console.Error.WriteLine($"Loi RPC: {exception.StatusCode} - {exception.Status.Detail}");
    Environment.ExitCode = 1;
}

