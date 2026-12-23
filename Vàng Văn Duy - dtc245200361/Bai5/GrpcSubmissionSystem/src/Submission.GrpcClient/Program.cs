using EduSubmit.Grpc;
using Google.Protobuf;
using Grpc.Net.Client;
using System.Text.Json;

var gradingUrl = args.FirstOrDefault() ?? "http://localhost:5101";
var answer = args.Length > 1
    ? string.Join(' ', args.Skip(1))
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

var reply = await grading.GradeSubmissionAsync(request);
Console.WriteLine($"Submission {reply.SubmissionId}: {reply.Score} diem");
Console.WriteLine($"Feedback: {reply.Feedback}");
Console.WriteLine($"Grader: {reply.Grader}");

var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);
var jsonRequest = JsonSerializer.SerializeToUtf8Bytes(
    new SubmissionRequest(request.SubmissionId, request.AssignmentId, request.StudentId, request.AnswerText),
    jsonOptions);
var jsonReply = JsonSerializer.SerializeToUtf8Bytes(
    new SubmissionReply(reply.SubmissionId, reply.Score, reply.Feedback, reply.Grader),
    jsonOptions);
var protobufRequestSize = request.CalculateSize() + 5;
var protobufReplySize = reply.CalculateSize() + 5;

Console.WriteLine($"Yeu cau : JSON {jsonRequest.Length} | Protobuf {protobufRequestSize}");
Console.WriteLine($"Phan hoi: JSON {jsonReply.Length} | Protobuf {protobufReplySize}");
Console.WriteLine($"Tong    : JSON {jsonRequest.Length + jsonReply.Length} | Protobuf {protobufRequestSize + protobufReplySize}");

var requestHex = Convert.ToHexString(request.ToByteArray());
Console.WriteLine($"Protobuf (hex): {requestHex[..Math.Min(requestHex.Length, 48)]}...");

internal sealed record SubmissionRequest(
    int SubmissionId,
    int AssignmentId,
    string StudentId,
    string AnswerText);

internal sealed record SubmissionReply(
    int SubmissionId,
    int Score,
    string Feedback,
    string Grader);
