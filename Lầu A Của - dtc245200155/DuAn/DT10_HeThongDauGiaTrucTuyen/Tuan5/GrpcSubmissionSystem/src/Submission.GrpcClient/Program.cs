using System.Text;
using System.Text.Json;
using EduSubmit.Grpc;
using Google.Protobuf;
using Grpc.Core;
using Grpc.Net.Client;

var gradingAddress = args.FirstOrDefault() ?? "http://localhost:5101";

using var channel = GrpcChannel.ForAddress(gradingAddress);
var client = new GradingService.GradingServiceClient(channel);

var request = new GradeSubmissionRequest
{
    SubmissionId = 1001,
    AssignmentId = 1,
    StudentId = "DTC245200155",
    AnswerText = "Xay dung API voi gRPC va Protobuf dung ki thuat HTTP/2 va ma hoa nhi phan."
};

Console.WriteLine("===== 1. GOI TRUC TIEP gRPC GradeSubmission =====");
try
{
    var reply = await client.GradeSubmissionAsync(request);
    Console.WriteLine($"SubmissionId : {reply.SubmissionId}");
    Console.WriteLine($"Score        : {reply.Score}");
    Console.WriteLine($"Feedback     : {reply.Feedback}");
    Console.WriteLine($"Grader       : {reply.Grader}");

    Console.WriteLine("\n===== 2. DO KICH THUOC JSON VA PROTOBUF =====");
    var jsonOptions = new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    var jsonReq = JsonSerializer.Serialize(new
    {
        request.SubmissionId,
        request.AssignmentId,
        request.StudentId,
        request.AnswerText
    }, jsonOptions);
    var jsonReqBytes = Encoding.UTF8.GetByteCount(jsonReq);
    var protoReqBytes = request.ToByteArray().Length;

    var jsonRep = JsonSerializer.Serialize(new
    {
        reply.SubmissionId,
        reply.Score,
        reply.Feedback,
        reply.Grader
    }, jsonOptions);
    var jsonRepBytes = Encoding.UTF8.GetByteCount(jsonRep);
    var protoRepBytes = reply.ToByteArray().Length;

    var totalJson = jsonReqBytes + jsonRepBytes;
    var totalProto = protoReqBytes + protoRepBytes;
    var savedPct = totalJson > 0 ? (1.0 - (double)totalProto / totalJson) * 100.0 : 0.0;

    Console.WriteLine($"Yeu cau (Request)  : JSON = {jsonReqBytes} byte | Protobuf = {protoReqBytes} byte");
    Console.WriteLine($"Phan hoi (Reply)   : JSON = {jsonRepBytes} byte | Protobuf = {protoRepBytes} byte");
    Console.WriteLine($"Tong cong          : JSON = {totalJson} byte | Protobuf = {totalProto} byte (tiet kiem {savedPct:F1}%)");

    Console.WriteLine("\n===== 3. BT1 - LICH SU NOP BAI (GetSubmissionHistory) =====");
    var history = await client.GetSubmissionHistoryAsync(new SubmissionHistoryRequest());
    Console.WriteLine($"Tong so luot da cham: {history.Items.Count}");
    foreach (var item in history.Items)
    {
        Console.WriteLine($"- #{item.SubmissionId} | SV: {item.StudentId} | Diem: {item.Score} | {item.Grader}");
    }

    Console.WriteLine("\n===== 4. PHA THU DEADLINE EXCEEDED =====");
    try
    {
        await client.GradeSubmissionAsync(
            request,
            deadline: DateTime.UtcNow.AddMilliseconds(-1));
    }
    catch (RpcException ex)
    {
        Console.WriteLine($"Loi RPC mong doi: {ex.StatusCode}");
    }
}
catch (RpcException ex)
{
    Console.WriteLine($"Loi gRPC ({ex.StatusCode}): {ex.Status.Detail}");
}
