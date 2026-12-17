using System.Text;
using System.Text.Json;
using EduSubmit.Grpc;
using Google.Protobuf;
using Grpc.Core;
using Grpc.Net.Client;

var address = args.Length > 0 ? args[0] : "http://localhost:5101";
using var channel = GrpcChannel.ForAddress(address);
var client = new GradingService.GradingServiceClient(channel);

var req = new GradeSubmissionRequest
{
    SubmissionId = 0,
    AssignmentId = "BT01",
    StudentId = "SV001",
    AnswerText = "gRPC su dung HTTP/2 va Protocol Buffers de truyen du lieu nhi phan nhanh va gon hon JSON."
};

// So sanh kich thuoc JSON va Protobuf
var jsonBytes = Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(new
{
    submissionId = req.SubmissionId,
    assignmentId = req.AssignmentId,
    studentId = req.StudentId,
    answerText = req.AnswerText
}));
var protoBytes = req.CalculateSize() + 5; // +5 byte gRPC frame header

Console.WriteLine($"JSON size    : {jsonBytes} bytes");
Console.WriteLine($"Protobuf size: {protoBytes} bytes (payload {req.CalculateSize()} + 5 byte header)");

try
{
    var reply = await client.GradeSubmissionAsync(req, deadline: DateTime.UtcNow.AddSeconds(3));
    Console.WriteLine($"\n[Ket qua cham] ID={reply.SubmissionId}, Diem={reply.Score}, Nhan xet=\"{reply.Feedback}\", Grader={reply.Grader}");

    var history = await client.GetSubmissionHistoryAsync(
        new HistoryRequest { StudentId = "SV001" },
        deadline: DateTime.UtcNow.AddSeconds(3));

    Console.WriteLine($"\n[Lich su cham bai cua {history.StudentId}] ({history.Records.Count} ban ghi):");
    foreach (var r in history.Records)
    {
        Console.WriteLine($"- #{r.SubmissionId} | BT={r.AssignmentId} | Diem={r.Score} | {r.GradedAt} | {r.Feedback}");
    }
}
catch (RpcException ex)
{
    Console.WriteLine($"[RpcException] StatusCode={ex.StatusCode}, Detail={ex.Status.Detail}");
}
