using System.Net.Http.Json;
using System.Text.Json;
using EduSubmit.Grpc;
using Grpc.Core;
using Grpc.Net.Client;
using Submission.GrpcClient;

var urls = args.Where(a => a.StartsWith("http")).ToArray();
var gradingUrl = urls.ElementAtOrDefault(0) ?? "http://localhost:5101";
var apiUrl = urls.ElementAtOrDefault(1) ?? "http://localhost:5000";
var benchmarkUrl = urls.ElementAtOrDefault(2) ?? "http://localhost:5102";
using var channel = GrpcChannel.ForAddress(gradingUrl);
var grading = new GradingService.GradingServiceClient(channel);
using var http = new HttpClient { BaseAddress = new Uri(apiUrl), Timeout = TimeSpan.FromSeconds(10) };
var checks = 0;
DateTime Deadline() => DateTime.UtcNow.AddSeconds(5);
void Check(bool condition, string label)
{
    if (!condition) throw new InvalidOperationException(label);
    Console.WriteLine($"PASS {++checks}: {label}");
}
async Task Error(Func<Task> action, StatusCode expected, string label)
{
    try { await action(); }
    catch (RpcException ex)
    {
        Check(ex.StatusCode == expected, $"{label}: {ex.StatusCode} - {ex.Status.Detail}");
        return;
    }
    throw new InvalidOperationException($"{label}: khong co loi {expected}");
}
GradeSubmissionRequest Request(int id, string answer, string student = "DIRECT") => new()
{
    SubmissionId = id, AssignmentId = 1, StudentId = student, AnswerText = answer
};

try
{
    Console.WriteLine($"EduSubmit gRPC -> {gradingUrl}; REST -> {apiUrl}");
    if (args.Contains("--expect-unavailable") || args.Contains("--expect-http1"))
    {
        await Error(async () => await grading.GradeSubmissionAsync(Request(9001, "ok"), deadline: Deadline()),
            args.Contains("--expect-http1") ? StatusCode.Internal : StatusCode.Unavailable,
            "Thu ket noi dich vu");
        return 0;
    }
    if (args.Contains("--benchmark-only"))
    {
        await Benchmark.Run(gradingUrl, benchmarkUrl);
        return 0;
    }

    Console.WriteLine("(1) Goi gRPC truc tiep va kiem tra cac nguong sau Trim");
    var directStudent = $"DIRECT-{Guid.NewGuid():N}";
    var cases = new[] { ("ok", 3), (new string('a', 11), 3), (new string('a', 12), 6),
        (new string('a', 39), 6), (new string('a', 40), 8), (new string('a', 79), 8),
        (new string('a', 80), 10), ("  ok  ", 3) };
    for (var i = 0; i < cases.Length; i++)
    {
        var (answer, score) = cases[i];
        var reply = await grading.GradeSubmissionAsync(Request(9001 + i, answer, directStudent), deadline: Deadline());
        Check(reply.SubmissionId == 9001 + i && reply.Score == score && reply.Grader == "Grading.GrpcService",
            $"Bai {reply.SubmissionId}, do dai trim {answer.Trim().Length}: {reply.Score} diem");
    }
    await Error(async () => await grading.GradeSubmissionAsync(Request(0, "ok"), deadline: Deadline()),
        StatusCode.InvalidArgument, "submission_id khong hop le");
    await Error(async () => await grading.GradeSubmissionAsync(Request(9999, ""), deadline: Deadline()),
        StatusCode.InvalidArgument, "answer_text rong");
    await Error(async () => await grading.GetSubmissionHistoryAsync(new HistoryRequest(), deadline: Deadline()),
        StatusCode.InvalidArgument, "Lich su thieu student_id");
    var missing = await grading.GetSubmissionHistoryAsync(new HistoryRequest { StudentId = $"NONE-{Guid.NewGuid():N}" }, deadline: Deadline());
    Check(missing.Records.Count == 0, "Sinh vien chua nop co lich su rong");
    var directHistory = await grading.GetSubmissionHistoryAsync(new HistoryRequest { StudentId = directStudent }, deadline: Deadline());
    Check(directHistory.Records.Count == cases.Length && directHistory.Records.All(r =>
        r.StudentId == directStudent && r.AssignmentId == 1 && DateTimeOffset.TryParse(r.GradedAt, out _)),
        "BT1: luu du bai, student_id, assignment_id va graded_at");

    Console.WriteLine("(2) Watch theo sinh vien, nop xen ke SV khac qua REST");
    var student = $"WATCH-{Guid.NewGuid():N}";
    using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
    using var stream = grading.WatchSubmissions(new WatchRequest { StudentId = student },
        cancellationToken: cancellation.Token, deadline: DateTime.UtcNow.AddSeconds(12));
    var headers = await stream.ResponseHeadersAsync;
    Check(headers.GetValue("watch-ready") == "true", "Server xac nhan da dang ky Watch");
    var observed = new List<GradeRecord>();
    var reading = Task.Run(async () =>
    {
        try
        {
            await foreach (var record in stream.ResponseStream.ReadAllAsync())
            {
                observed.Add(record);
                Console.WriteLine($"[luong] bai {record.SubmissionId}, {record.StudentId}, {record.Score} diem, {record.GradedAt}");
                if (observed.Count == 2) cancellation.Cancel();
            }
        }
        catch (RpcException ex) when (ex.StatusCode == StatusCode.Cancelled && cancellation.IsCancellationRequested) { }
    });
    async Task<int> Submit(string who, string answer, int expected)
    {
        using var response = await http.PostAsJsonAsync("/api/submissions", new { assignmentId = 1, studentId = who, answerText = answer });
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = document.RootElement;
        var id = root.GetProperty("submissionId").GetInt32();
        Check(root.GetProperty("score").GetInt32() == expected && root.GetProperty("grader").GetString() == "Grading.GrpcService",
            $"REST -> gRPC: bai {id} cua {who} duoc {expected} diem");
        return id;
    }
    var first = await Submit(student, new string('a', 12), 6);
    var other = await Submit($"OTHER-{Guid.NewGuid():N}", new string('b', 40), 8);
    var second = await Submit(student, new string('c', 80), 10);
    await reading;
    Check(observed.Count == 2 && observed.All(r => r.StudentId == student) &&
        observed.Select(r => r.SubmissionId).SequenceEqual(new[] { first, second }) &&
        observed.All(r => r.SubmissionId != other), "BT2: chi nhan 2 bai dung sinh vien, dung thu tu");
    var history = await grading.GetSubmissionHistoryAsync(new HistoryRequest { StudentId = student }, deadline: Deadline());
    Check(history.Records.Select(r => r.SubmissionId).SequenceEqual(new[] { first, second }) &&
        history.Records.Select(r => r.Score).SequenceEqual(new[] { 6, 10 }), "BT1: lich su khop voi hai thong bao streaming");
    using (var restHistory = await http.GetAsync($"/api/submissions/history/{student}"))
    {
        restHistory.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await restHistory.Content.ReadAsStringAsync());
        Check(document.RootElement.GetProperty("records").GetArrayLength() == 2, "REST doc lai lich su co 2 bai");
    }
    await Error(async () =>
    {
        using var call = grading.WatchSubmissions(new WatchRequest(), deadline: Deadline());
        await foreach (var record in call.ResponseStream.ReadAllAsync()) { }
    }, StatusCode.InvalidArgument, "Watch thieu student_id");

    Console.WriteLine("(3) Do JSON / Protobuf va BT3: 100 lan moi giao thuc");
    await Benchmark.Run(gradingUrl, benchmarkUrl);
    var benchHistory = await grading.GetSubmissionHistoryAsync(new HistoryRequest { StudentId = "BENCH" }, deadline: Deadline());
    Check(benchHistory.Records.Count == 0, "BENCH khong lam day lich su");
    Console.WriteLine($"EDU RESULT: {checks} checks passed; benchmark 100 REST + 100 gRPC.");
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine($"FAIL: {ex.Message}");
    return 1;
}
