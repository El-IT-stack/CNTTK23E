using System.Text;
using System.Text.Json;
using EduSubmit.Grpc;
using Google.Protobuf;
using Grpc.Core;
using Grpc.Net.Client;

var gradingUrl = args.Length > 0 ? args[0] : "http://localhost:5101";
var answer = "gRPC dung hop dong .proto de tao client stub va server stub.";

using var channel = GrpcChannel.ForAddress(gradingUrl);
var grading = new GradingService.GradingServiceClient(channel);

var request = new GradeSubmissionRequest
{
    SubmissionId = 2001,
    AssignmentId = 1,
    StudentId = "MEASR",
    AnswerText = answer
};

try
{
    var reply = await grading.GradeSubmissionAsync(
        request,
        deadline: DateTime.UtcNow.AddSeconds(3));

    Console.WriteLine("Goi gRPC truc tiep:");
    Console.WriteLine($"SubmissionId: {reply.SubmissionId}");
    Console.WriteLine($"Score       : {reply.Score}");
    Console.WriteLine($"Feedback    : {reply.Feedback}");
    Console.WriteLine($"Grader      : {reply.Grader}");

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
    var requestProtobufBytes = request.CalculateSize() + 5;
    var replyJsonBytes = Encoding.UTF8.GetByteCount(replyJson);
    var replyProtobufBytes = reply.CalculateSize() + 5;
    var totalJsonBytes = requestJsonBytes + replyJsonBytes;
    var totalProtobufBytes = requestProtobufBytes + replyProtobufBytes;

    Console.WriteLine();
    Console.WriteLine("So sanh kich thuoc noi dung goi tin:");
    Console.WriteLine($"Yeu cau  : JSON {requestJsonBytes,3} byte | Protobuf {requestProtobufBytes,3} byte");
    Console.WriteLine($"Phan hoi : JSON {replyJsonBytes,3} byte | Protobuf {replyProtobufBytes,3} byte");
    Console.WriteLine($"Tong     : JSON {totalJsonBytes,3} byte | Protobuf {totalProtobufBytes,3} byte");
    Console.WriteLine($"Ty le Protobuf/JSON: {(double)totalProtobufBytes / totalJsonBytes:P1}");
    Console.WriteLine($"Protobuf request payload (hex): {Convert.ToHexString(request.ToByteArray())}");
    Console.WriteLine("Ghi chu: so Protobuf tren gom 5 byte khung gRPC, chua gom header HTTP/2/TCP.");

    Console.WriteLine();
    Console.WriteLine("BT1 - GetSubmissionHistory:");

    await grading.GradeSubmissionAsync(new GradeSubmissionRequest
    {
        SubmissionId = 3001,
        AssignmentId = 1,
        StudentId = "SV001",
        AnswerText = "Cau tra loi thu nhat cua sinh vien SV001."
    });
    await grading.GradeSubmissionAsync(new GradeSubmissionRequest
    {
        SubmissionId = 3002,
        AssignmentId = 2,
        StudentId = "SV001",
        AnswerText = new string('x', 80)
    });
    await grading.GradeSubmissionAsync(new GradeSubmissionRequest
    {
        SubmissionId = 3003,
        AssignmentId = 1,
        StudentId = "SV002",
        AnswerText = "ok"
    });

    foreach (var studentId in new[] { "SV001", "SV002", "SV999" })
    {
        var history = await grading.GetSubmissionHistoryAsync(
            new HistoryRequest { StudentId = studentId });
        Console.WriteLine($"{studentId}: {history.Records.Count} ban ghi");

        foreach (var record in history.Records)
        {
            Console.WriteLine(
                $"  bai {record.SubmissionId}, assignment {record.AssignmentId}: " +
                $"{record.Score} diem luc {record.GradedAt}");
        }
    }

    try
    {
        await grading.GetSubmissionHistoryAsync(new HistoryRequest { StudentId = "" });
    }
    catch (RpcException ex) when (ex.StatusCode == StatusCode.InvalidArgument)
    {
        Console.WriteLine($"student_id rong -> Loi RPC: {ex.StatusCode} - {ex.Status.Detail}");
    }
}
catch (RpcException ex)
{
    Console.WriteLine($"Loi RPC: {ex.StatusCode} - {ex.Status.Detail}");
}
