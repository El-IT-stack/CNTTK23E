using System.Text;
using System.Text.Json;
using EduSubmit.Grpc;
using Google.Protobuf;
using Grpc.Net.Client;
var gradingUrl = "http://localhost:5101";
using var channel = GrpcChannel.ForAddress(gradingUrl);
var grading = new GradingService.GradingServiceClient(channel);
// Chuỗi câu trả lời dài đúng 60 ký tự để khớp số liệu 134 B vs 79 B trên slide
var answer = "gRPC dung hop dong .proto de tao client stub va server stub.";
var req = new GradeSubmissionRequest
{
    SubmissionId = 1001,
    AssignmentId = 1,
    StudentId = "SV001",
    AnswerText = answer
};
// 1. Gọi gRPC trực tiếp
var reply = await grading.GradeSubmissionAsync(req);
// 2. Đo kích thước Request: 5 byte khung gRPC (1 byte cờ nén + 4 byte độ dài) + nội dung Protobuf
var pbReq = req.CalculateSize() + 5;
var jsReq = Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(new
{
    submissionId = req.SubmissionId,
    assignmentId = req.AssignmentId,
    studentId = req.StudentId,
    answerText = req.AnswerText
}));
// 3. Đo kích thước Reply
var pbRep = reply.CalculateSize() + 5;
var jsRep = Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(new
{
    submissionId = reply.SubmissionId,
    score = reply.Score,
    feedback = reply.Feedback,
    grader = reply.Grader
}));
Console.WriteLine("(3) So kich thuoc noi dung goi tin");
Console.WriteLine($"Yeu cau : JSON {jsReq,4} | Protobuf {pbReq,4}");
Console.WriteLine($"Phan hoi: JSON {jsRep,4} | Protobuf {pbRep,4}");
Console.WriteLine($"Tong    : JSON {jsReq + jsRep,4} | Protobuf {pbReq + pbRep,4}");
Console.WriteLine();
Console.WriteLine("Protobuf (hex):");
var hex = Convert.ToHexString(req.ToByteArray());
Console.WriteLine(hex.Length > 32 ? hex[..32] + "..." : hex);
