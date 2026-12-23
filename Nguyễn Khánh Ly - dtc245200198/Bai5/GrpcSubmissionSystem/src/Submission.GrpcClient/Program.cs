using System.Text;
using System.Text.Json;
using EduSubmit.Grpc;
using Google.Protobuf;
using Grpc.Core;
using Grpc.Net.Client;

var gradingUrl = args.Length > 0 ? args[0] : "http://localhost:5101";
var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);

using var channel = GrpcChannel.ForAddress(gradingUrl);
var client = new GradingService.GradingServiceClient(channel);

Console.WriteLine($"Da ket noi toi Grading.GrpcService tai {gradingUrl}.\n");

// === 1. Goi truc tiep GradeSubmissionAsync cho SV001 (lan 1) ===
Console.WriteLine("=== 1. Goi gRPC truc tiep: GradeSubmission ===");
var req1 = new GradeSubmissionRequest
{
    SubmissionId = 1001,
    AssignmentId = 1,
    StudentId = "SV001",
    AnswerText = "gRPC dung hop dong .proto de tao client stub va server stub."
};

var reply1 = await client.GradeSubmissionAsync(req1, deadline: DateTime.UtcNow.AddSeconds(3));
Console.WriteLine($"Lan 1 (SV001): submissionId={reply1.SubmissionId}, score={reply1.Score}, grader={reply1.Grader}");
Console.WriteLine($"  Feedback: {reply1.Feedback}");

// === 2. Do kich thuoc JSON vs Protobuf tu object thuc te ===
Console.WriteLine("\n=== 2. Do kich thuoc JSON vs Protobuf (tu object thuc te) ===");
var jsonReqText = JsonSerializer.Serialize(new
{
    submissionId = req1.SubmissionId,
    assignmentId = req1.AssignmentId,
    studentId = req1.StudentId,
    answerText = req1.AnswerText
}, jsonOptions);

var jsonReqBytes = Encoding.UTF8.GetByteCount(jsonReqText);
var protoReqPayloadBytes = req1.CalculateSize();
var protoReqGrpcBytes = protoReqPayloadBytes + 5; // + 5 byte gRPC framing (1 byte compressed flag + 4 byte message length)

var jsonReplyText = JsonSerializer.Serialize(new
{
    submissionId = reply1.SubmissionId,
    score = reply1.Score,
    feedback = reply1.Feedback,
    grader = reply1.Grader
}, jsonOptions);

var jsonReplyBytes = Encoding.UTF8.GetByteCount(jsonReplyText);
var protoReplyPayloadBytes = reply1.CalculateSize();
var protoReplyGrpcBytes = protoReplyPayloadBytes + 5;

var jsonTotal = jsonReqBytes + jsonReplyBytes;
var protoTotal = protoReqGrpcBytes + protoReplyGrpcBytes;
var ratioPct = jsonTotal > 0 ? Math.Round(protoTotal * 100.0 / jsonTotal, 1) : 0;

Console.WriteLine($"Yeu cau : JSON {jsonReqBytes} B | Protobuf {protoReqPayloadBytes} B + 5 B khung = {protoReqGrpcBytes} B");
Console.WriteLine($"Phan hoi: JSON {jsonReplyBytes} B | Protobuf {protoReplyPayloadBytes} B + 5 B khung = {protoReplyGrpcBytes} B");
Console.WriteLine($"Tong    : JSON {jsonTotal} B | Protobuf {protoTotal} B (ti le {ratioPct}%)");
Console.WriteLine($"Protobuf request hex: {Convert.ToHexString(req1.ToByteArray())}");

// === 3. Cham them bai cho SV001 (lan 2) va SV002 de kiem thu BT1 ===
Console.WriteLine("\n=== 3. Cham them bai cho SV001 (lan 2) va SV002 ===");
var req2 = new GradeSubmissionRequest
{
    SubmissionId = 0, // May chu tu cap ma tang dan
    AssignmentId = 2,
    StudentId = "SV001",
    AnswerText = "gRPC su dung HTTP/2 de da luong tren mot ket noi TCP va dung Protobuf nhi phan de dong goi gon nhe."
};
var reply2 = await client.GradeSubmissionAsync(req2, deadline: DateTime.UtcNow.AddSeconds(3));
Console.WriteLine($"Lan 2 (SV001): submissionId={reply2.SubmissionId}, score={reply2.Score}");

var reqSv002 = new GradeSubmissionRequest
{
    SubmissionId = 0,
    AssignmentId = 1,
    StudentId = "SV002",
    AnswerText = "ok"
};
var replySv002 = await client.GradeSubmissionAsync(reqSv002, deadline: DateTime.UtcNow.AddSeconds(3));
Console.WriteLine($"Bai cua SV002: submissionId={replySv002.SubmissionId}, score={replySv002.Score}");

// === 4. Kiem thu BT1: GetSubmissionHistory ===
Console.WriteLine("\n=== 4. BT1: GetSubmissionHistory ===");
var historySv001 = await client.GetSubmissionHistoryAsync(new HistoryRequest { StudentId = "SV001" });
Console.WriteLine($"Lich su cua {historySv001.StudentId} ({historySv001.Records.Count} bai):");
foreach (var rec in historySv001.Records)
{
    Console.WriteLine($"  - bai {rec.SubmissionId} | BT {rec.AssignmentId} | SV {rec.StudentId} | {rec.Score} diem | luc {rec.GradedAt}");
}

var historySv002 = await client.GetSubmissionHistoryAsync(new HistoryRequest { StudentId = "SV002" });
Console.WriteLine($"Lich su cua {historySv002.StudentId} ({historySv002.Records.Count} bai):");
foreach (var rec in historySv002.Records)
{
    Console.WriteLine($"  - bai {rec.SubmissionId} | BT {rec.AssignmentId} | SV {rec.StudentId} | {rec.Score} diem | luc {rec.GradedAt}");
}

var historyEmptyStudent = await client.GetSubmissionHistoryAsync(new HistoryRequest { StudentId = "SV999" });
Console.WriteLine($"Lich su cua {historyEmptyStudent.StudentId}: {historyEmptyStudent.Records.Count} bai (rong)");

Console.WriteLine("\n=== 5. BT1: GetSubmissionHistory voi student_id rong ===");
try
{
    await client.GetSubmissionHistoryAsync(new HistoryRequest { StudentId = "" });
}
catch (RpcException ex)
{
    Console.WriteLine($"student_id rong -> Loi RPC: {ex.StatusCode} - {ex.Status.Detail}");
}
