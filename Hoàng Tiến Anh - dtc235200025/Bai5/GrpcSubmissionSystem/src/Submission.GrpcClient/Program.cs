using System.Text.Json;
using EduSubmit.Grpc;
using Google.Protobuf;
using Grpc.Core;
using Grpc.Net.Client;

var gradingUrl = args.FirstOrDefault() ?? "http://localhost:5101";
var command = args.Skip(1).FirstOrDefault() ?? "demo";
var studentId = args.Skip(2).FirstOrDefault() ?? "SV001";
using var channel = GrpcChannel.ForAddress(gradingUrl);
var client = new GradingService.GradingServiceClient(channel);

try
{
    switch (command)
    {
        case "demo":
            var request = new GradeSubmissionRequest
            {
                SubmissionId = 1001,
                AssignmentId = 1,
                StudentId = studentId,
                AnswerText = "gRPC dung hop dong .proto de tao client stub va server stub."
            };
            using (var call = client.GradeSubmissionAsync(request, deadline: Deadline()))
            {
                var reply = await call;
                Console.WriteLine($"Bai {reply.SubmissionId}: {reply.Score} diem - {reply.Grader}");
                Console.WriteLine(reply.Feedback);
                Measure("Yeu cau", request,
                    new { request.SubmissionId, request.AssignmentId, request.StudentId, request.AnswerText });
                Measure("Phan hoi", reply, new { reply.SubmissionId, reply.Score, reply.Feedback, reply.Grader });
                Console.WriteLine($"Protobuf (hex): {Convert.ToHexString(request.ToByteArray())}");
            }
            await ShowHistory();
            break;
        case "history":
            await ShowHistory();
            break;
        case "watch":
            using (var call = client.WatchSubmissions(new WatchRequest { StudentId = studentId },
                deadline: DateTime.UtcNow.AddSeconds(30)))
            {
                await call.ResponseHeadersAsync;
                Console.WriteLine($"Dang theo doi bai nop cua {studentId} trong 30 giay.");
                await foreach (var record in call.ResponseStream.ReadAllAsync())
                    PrintRecord(record);
            }
            break;
        default:
            Console.Error.WriteLine("Su dung: Submission.GrpcClient [url] [demo|history|watch] [studentId]");
            return 2;
    }
}
catch (RpcException ex)
{
    Console.Error.WriteLine($"{ex.StatusCode}: {ex.Status.Detail}");
    return command == "watch" && ex.StatusCode == StatusCode.DeadlineExceeded ? 0 : 1;
}

return 0;

static DateTime Deadline() => DateTime.UtcNow.AddSeconds(3);

async Task ShowHistory()
{
    using var call = client.GetSubmissionHistoryAsync(new HistoryRequest { StudentId = studentId },
        deadline: Deadline());
    var history = await call;
    Console.WriteLine($"Lich su {history.StudentId}: {history.Records.Count} bai");
    foreach (var record in history.Records)
        PrintRecord(record);
}

static void PrintRecord(GradeRecord record)
    => Console.WriteLine($"  #{record.SubmissionId}, de {record.AssignmentId}, {record.Score} diem, {record.GradedAt}");

static void Measure(string label, IMessage protobuf, object json)
{
    var size = JsonSerializer.SerializeToUtf8Bytes(json, new JsonSerializerOptions(JsonSerializerDefaults.Web)).Length;
    Console.WriteLine($"{label}: JSON {size} B | Protobuf {protobuf.CalculateSize() + 5} B (gom khung gRPC)");
}
