using System.Text;
using System.Text.Json;
using EduSubmit.Grpc;
using Google.Protobuf;
using Grpc.Core;
using Grpc.Net.Client;

Console.OutputEncoding = Encoding.UTF8;

var gradingUrl = args.Length > 0 ? args[0] : "http://localhost:5101";

using var channel = GrpcChannel.ForAddress(gradingUrl);
var grading = new GradingService.GradingServiceClient(channel);

var answer60 = "gRPC dung hop dong .proto de tao client stub va server stub.";

try
{
    Console.WriteLine($"(1) Goi truc tiep GradeSubmission qua gRPC ({gradingUrl})");
    var req1 = new GradeSubmissionRequest
    {
        SubmissionId = 1001,
        AssignmentId = 1,
        StudentId = "SV001",
        AnswerText = answer60
    };

    var reply1 = await grading.GradeSubmissionAsync(req1, deadline: DateTime.UtcNow.AddSeconds(3));
    Console.WriteLine($"  Ket qua: submissionId={reply1.SubmissionId}, score={reply1.Score}, grader={reply1.Grader}");
    Console.WriteLine($"  Feedback: {reply1.Feedback}");

    // Goi them 1 bai nua cho SV001 (80+ ky tu -> 10 diem) de test BT1 lich su
    var req2 = new GradeSubmissionRequest
    {
        SubmissionId = 1002,
        AssignmentId = 2,
        StudentId = "SV001",
        AnswerText = "gRPC su dung HTTP/2 va Protocol Buffers de goi thu tuc noi bo giua hai dich vu nhanh gon va an toan kieu."
    };
    var reply2 = await grading.GradeSubmissionAsync(req2, deadline: DateTime.UtcNow.AddSeconds(3));
    Console.WriteLine($"  Bai 2  : submissionId={reply2.SubmissionId}, score={reply2.Score}, grader={reply2.Grader}");

    // (2) BT1: Goi GetSubmissionHistory cho SV001 va thu student_id rong
    Console.WriteLine("\n(2) BT1 - GetSubmissionHistory(\"SV001\")");
    var history = await grading.GetSubmissionHistoryAsync(new HistoryRequest { StudentId = "SV001" });
    foreach (var rec in history.Records)
    {
        Console.WriteLine($"  - bai {rec.SubmissionId} (BT {rec.AssignmentId}): {rec.Score} diem luc {rec.GradedAt}");
    }

    try
    {
        await grading.GetSubmissionHistoryAsync(new HistoryRequest { StudentId = "" });
    }
    catch (RpcException ex) when (ex.StatusCode == StatusCode.InvalidArgument)
    {
        Console.WriteLine($"  student_id rong -> Loi RPC: {ex.StatusCode} ({ex.Status.Detail})");
    }

    // (3) Do kich thuoc JSON (REST) vs Protobuf (gRPC)
    Console.WriteLine("\n(3) So kich thuoc noi dung goi tin (JSON vs Protobuf)");
    var jsonReq = JsonSerializer.Serialize(new
    {
        submissionId = req1.SubmissionId,
        assignmentId = req1.AssignmentId,
        studentId = req1.StudentId,
        answerText = req1.AnswerText
    });
    var jsonRep = JsonSerializer.Serialize(new
    {
        submissionId = reply1.SubmissionId,
        score = reply1.Score,
        feedback = reply1.Feedback,
        grader = reply1.Grader
    });

    int jsonReqBytes = Encoding.UTF8.GetByteCount(jsonReq);
    int pbReqBytes = req1.CalculateSize() + 5; // 5 byte gRPC length-prefixed frame

    int jsonRepBytes = Encoding.UTF8.GetByteCount(jsonRep);
    int pbRepBytes = reply1.CalculateSize() + 5;

    int jsonTotal = jsonReqBytes + jsonRepBytes;
    int pbTotal = pbReqBytes + pbRepBytes;

    Console.WriteLine($"  Yeu cau : JSON {jsonReqBytes,3} B | Protobuf {pbReqBytes,3} B (tiet kiem {Math.Round((1.0 - (double)pbReqBytes / jsonReqBytes) * 100, 1)}%)");
    Console.WriteLine($"  Phan hoi: JSON {jsonRepBytes,3} B | Protobuf {pbRepBytes,3} B (tiet kiem {Math.Round((1.0 - (double)pbRepBytes / jsonRepBytes) * 100, 1)}%)");
    Console.WriteLine($"  Tong    : JSON {jsonTotal,3} B | Protobuf {pbTotal,3} B (con {Math.Round((double)pbTotal / jsonTotal * 100, 1)}%)");

    var hex = Convert.ToHexString(req1.ToByteArray());
    Console.WriteLine($"  Protobuf (hex): {(hex.Length > 48 ? hex[..48] + "..." : hex)}");
}
catch (RpcException ex)
{
    Console.WriteLine($"Loi gRPC: {ex.StatusCode} - {ex.Status.Detail}");
}
