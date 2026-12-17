
using EduSubmit.Grpc;
using Grpc.Net.Client;
using Grpc.Core;
using System.Text.Json;

// Ket noi truc tiep den Grading.GrpcService
using var channel = GrpcChannel.ForAddress("http://localhost:5101");

var client = new GradingService.GradingServiceClient(channel);

// BT1: Goi dich vu cham diem
var request = new GradeSubmissionRequest
{
    SubmissionId = 1002,
    AssignmentId = 1,
    StudentId = "SV004",
    AnswerText = "Day la bai nop duoc gui truc tiep bang gRPC."
};

var reply = await client.GradeSubmissionAsync(request);

Console.WriteLine("=== KET QUA CHAM BAI QUA GRPC ===");
Console.WriteLine($"Ma bai nop: {reply.SubmissionId}");
Console.WriteLine($"Diem: {reply.Score}");
Console.WriteLine($"Nhan xet: {reply.Feedback}");
Console.WriteLine($"Nguoi cham: {reply.Grader}");

// So sanh kich thuoc JSON va Protobuf
var json = JsonSerializer.Serialize(request);
var jsonBytes = System.Text.Encoding.UTF8.GetByteCount(json);
var protobufBytes = request.CalculateSize();

Console.WriteLine();
Console.WriteLine("=== SO SANH KICH THUOC REQUEST ===");
Console.WriteLine($"JSON: {jsonBytes} bytes");
Console.WriteLine($"Protobuf: {protobufBytes} bytes");

// BT1: Truy van lich su cham bai
var historyRequest = new HistoryRequest
{
    StudentId = "SV004"
};

var historyReply = await client.GetSubmissionHistoryAsync(historyRequest);

Console.WriteLine();
Console.WriteLine("=== LICH SU CHAM BAI ===");
Console.WriteLine($"Ma sinh vien: {historyReply.StudentId}");
Console.WriteLine($"So bai da cham: {historyReply.Records.Count}");

foreach (var record in historyReply.Records)
{
    Console.WriteLine("------------------------------");
    Console.WriteLine($"Ma bai nop: {record.SubmissionId}");
    Console.WriteLine($"Ma bai tap: {record.AssignmentId}");
    Console.WriteLine($"Diem: {record.Score}");
    Console.WriteLine($"Nhan xet: {record.Feedback}");
    Console.WriteLine($"Thoi gian cham: {record.GradedAt}");
}

// BT2: Theo doi ket qua cham bai theo luong Server Streaming
Console.WriteLine();
Console.WriteLine("=== BT2: THEO DOI BAI NOP REALTIME ===");
Console.WriteLine("Dang theo doi sinh vien SV001...");

using var cts = new CancellationTokenSource();

using var watchCall = client.WatchSubmissions(
    new WatchRequest { StudentId = "SV001" },
    cancellationToken: cts.Token
);

// Doc cac ket qua duoc server gui ve
var readTask = Task.Run(async () =>
{
    try
    {
        await foreach (var record in watchCall.ResponseStream.ReadAllAsync(cts.Token))
        {
            Console.WriteLine("------------------------------");
            Console.WriteLine("NHAN DUOC KET QUA MOI!");
            Console.WriteLine($"Ma sinh vien: {record.StudentId}");
            Console.WriteLine($"Ma bai nop: {record.SubmissionId}");
            Console.WriteLine($"Diem: {record.Score}");
            Console.WriteLine($"Nhan xet: {record.Feedback}");
        }
    }
    catch (RpcException ex) when (ex.StatusCode == StatusCode.Cancelled)
    {
        // Ket thuc theo doi
    }
});

// Cho server dang ky luong theo doi
await Task.Delay(1000);

// Tao bai nop moi cho SV001
Console.WriteLine();
Console.WriteLine("Gui bai nop moi cho SV001...");

await client.GradeSubmissionAsync(new GradeSubmissionRequest
{
    SubmissionId = 1003,
    AssignmentId = 1,
    StudentId = "SV001",
    AnswerText = "Bai nop moi cua sinh vien SV001 de kiem tra streaming."
});

// Tao bai nop cho SV002 de kiem tra loc theo sinh vien
Console.WriteLine("Gui bai nop cho SV002...");

await client.GradeSubmissionAsync(new GradeSubmissionRequest
{
    SubmissionId = 1004,
    AssignmentId = 1,
    StudentId = "SV002",
    AnswerText = "Bai nop cua sinh vien SV002."
});

// Cho nhan ket qua streaming
await Task.Delay(1500);

cts.Cancel();
await readTask;

Console.WriteLine();
Console.WriteLine("Da ket thuc theo doi SV001.");
