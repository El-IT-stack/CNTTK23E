using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using EduSubmit.Grpc;
using EduSubmit.Notifications;
using Grpc.Core;
using Grpc.Net.Client;

const string gradingAddressDefault = "http://localhost:5101";
const string apiAddressDefault = "http://localhost:5000";
var gradingAddress = Environment.GetEnvironmentVariable("EDUSUBMIT_GRADING_URL") ?? gradingAddressDefault;
var apiAddress = Environment.GetEnvironmentVariable("EDUSUBMIT_API_URL") ?? apiAddressDefault;
var notificationAddress = Environment.GetEnvironmentVariable("EDUSUBMIT_NOTIFICATION_URL") ?? "http://localhost:5002";
var command = args.FirstOrDefault()?.ToLowerInvariant() ?? "help";

using var gradingChannel = GrpcChannel.ForAddress(gradingAddress);
using var notificationChannel = GrpcChannel.ForAddress(notificationAddress);
var grading = new GradingService.GradingServiceClient(gradingChannel);
var notifications = new NotificationService.NotificationServiceClient(notificationChannel);
using var http = new HttpClient
{
    BaseAddress = new Uri(apiAddress),
    DefaultRequestVersion = HttpVersion.Version11,
    DefaultVersionPolicy = HttpVersionPolicy.RequestVersionOrLower
};

try
{
    switch (command)
    {
        case "submit":
        {
            var assignmentId = ReadPositiveInt("Assignment ID: ");
            var studentId = ReadRequired("Student ID: ");
            var answer = ReadRequired("Answer: ");
            var response = await http.PostAsJsonAsync("/api/submissions", new { assignmentId, studentId, answerText = answer });
            Console.WriteLine(await response.Content.ReadAsStringAsync());
            response.EnsureSuccessStatusCode();
            break;
        }
        case "history":
        {
            var studentId = args.ElementAtOrDefault(1) ?? ReadRequired("Student ID: ");
            var result = await grading.GetSubmissionHistoryAsync(new HistoryRequest { StudentId = studentId });
            Console.WriteLine($"History for {result.StudentId}");
            foreach (var record in result.Records)
                Console.WriteLine($"#{record.SubmissionId} assignment {record.AssignmentId}: {record.Score}/10 — {record.Feedback} ({record.GradedAt})");
            if (result.Records.Count == 0) Console.WriteLine("No submissions found.");
            break;
        }
        case "watch":
        {
            var studentId = args.ElementAtOrDefault(1) ?? ReadRequired("Student ID: ");
            using var cancellation = CreateCtrlCancellation();
            Console.WriteLine($"Watching graded submissions for {studentId}. Press Ctrl+C to stop.");
            using var call = grading.WatchSubmissions(new WatchRequest { StudentId = studentId }, cancellationToken: cancellation.Token);
            await foreach (var record in call.ResponseStream.ReadAllAsync(cancellation.Token))
                Console.WriteLine($"Submission {record.SubmissionId}: {record.Score}/10 at {record.GradedAt}");
            break;
        }
        case "notify":
        {
            var studentId = args.ElementAtOrDefault(1) ?? ReadRequired("Student ID: ");
            var message = args.ElementAtOrDefault(2) ?? ReadRequired("Notification: ");
            var reply = await notifications.SendNotificationAsync(new SendNotificationRequest
            {
                StudentId = studentId,
                Kind = NotificationKind.Announcement,
                Message = message
            });
            Console.WriteLine(reply.Accepted ? "Notification accepted." : "Notification rejected.");
            break;
        }
        case "watch-notifications":
        {
            var studentId = args.ElementAtOrDefault(1) ?? ReadRequired("Student ID: ");
            using var cancellation = CreateCtrlCancellation();
            Console.WriteLine($"Watching notifications for {studentId}. Press Ctrl+C to stop.");
            using var call = notifications.WatchNotifications(new WatchNotificationsRequest { StudentId = studentId }, cancellationToken: cancellation.Token);
            await foreach (var item in call.ResponseStream.ReadAllAsync(cancellation.Token))
                Console.WriteLine($"[{item.Kind}] {item.Message} ({item.CreatedAt})");
            break;
        }
        case "benchmark":
            await RunBenchmarkAsync(args.ElementAtOrDefault(1), grading, http);
            break;
        default:
            PrintUsage();
            break;
    }
}
catch (RpcException exception)
{
    Console.Error.WriteLine($"gRPC {exception.StatusCode}: {exception.Status.Detail}");
    Environment.ExitCode = 1;
}
catch (HttpRequestException exception)
{
    Console.Error.WriteLine($"HTTP request failed: {exception.Message}");
    Environment.ExitCode = 1;
}
catch (OperationCanceledException)
{
    Console.WriteLine("Stopped.");
}

static async Task RunBenchmarkAsync(string? countText, GradingService.GradingServiceClient grading, HttpClient http)
{
    var count = int.TryParse(countText, out var parsed) ? Math.Clamp(parsed, 1, 1000) : 100;
    var grpcElapsed = await MeasureAsync(async i =>
    {
        await grading.GradeSubmissionAsync(CreateRequest(20_000 + i));
    }, count);
    var restElapsed = await MeasureAsync(async i =>
    {
        var response = await http.PostAsJsonAsync("/api/submissions", new
        {
            assignmentId = 1,
            studentId = "BENCHMARK",
            answerText = "Benchmark answer text for the same grading task."
        });
        response.EnsureSuccessStatusCode();
    }, count);

    Console.WriteLine($"Calls: {count}");
    Console.WriteLine($"Direct gRPC: {grpcElapsed.TotalMilliseconds:F1} ms total; {grpcElapsed.TotalMilliseconds / count:F2} ms/call");
    Console.WriteLine($"REST API + internal gRPC: {restElapsed.TotalMilliseconds:F1} ms total; {restElapsed.TotalMilliseconds / count:F2} ms/call");
    Console.WriteLine("These timings include local runtime and network overhead; run several times before comparing.");
}

static async Task<TimeSpan> MeasureAsync(Func<int, Task> action, int count)
{
    var stopwatch = Stopwatch.StartNew();
    for (var i = 0; i < count; i++) await action(i);
    stopwatch.Stop();
    return stopwatch.Elapsed;
}

static GradeSubmissionRequest CreateRequest(int submissionId) => new()
{
    SubmissionId = submissionId,
    AssignmentId = 1,
    StudentId = "BENCHMARK",
    AnswerText = "Benchmark answer text for the same grading task."
};

static int ReadPositiveInt(string prompt)
{
    while (true)
    {
        Console.Write(prompt);
        if (int.TryParse(Console.ReadLine(), out var value) && value > 0) return value;
        Console.WriteLine("Enter a positive whole number.");
    }
}

static string ReadRequired(string prompt)
{
    while (true)
    {
        Console.Write(prompt);
        var value = Console.ReadLine();
        if (!string.IsNullOrWhiteSpace(value)) return value.Trim();
        Console.WriteLine("This value is required.");
    }
}

static CancellationTokenSource CreateCtrlCancellation()
{
    var cancellation = new CancellationTokenSource();
    ConsoleCancelEventHandler handler = (_, eventArgs) =>
    {
        eventArgs.Cancel = true;
        cancellation.Cancel();
    };
    Console.CancelKeyPress += handler;
    cancellation.Token.Register(() => Console.CancelKeyPress -= handler);
    return cancellation;
}

static void PrintUsage()
{
    Console.WriteLine("EduSubmit client commands:");
    Console.WriteLine("  submit                       Submit an answer through the REST API");
    Console.WriteLine("  history <studentId>          Read a student's grading history over gRPC");
    Console.WriteLine("  watch <studentId>            Stream new grading results over gRPC");
    Console.WriteLine("  notify <studentId> <message> Send a gRPC notification");
    Console.WriteLine("  watch-notifications <id>     Stream notifications over gRPC");
    Console.WriteLine("  benchmark [count]            Compare direct gRPC and REST-to-gRPC calls (default 100)");
    Console.WriteLine("Set EDUSUBMIT_GRADING_URL, EDUSUBMIT_API_URL and EDUSUBMIT_NOTIFICATION_URL to change service addresses.");
}

