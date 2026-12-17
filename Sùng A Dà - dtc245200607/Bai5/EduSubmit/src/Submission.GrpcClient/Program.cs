using System.Net.Http.Json;
using System.Diagnostics;
using System.Text.Json;
using EduSubmit.Grpc;
using Grpc.Net.Client;

var apiUrl = args.Length > 0 ? args[0] : "http://localhost:5000";
var gradingUrl = args.Length > 1 ? args[1] : "http://localhost:5101";
using var http = new HttpClient { BaseAddress = new Uri(apiUrl) };
using var channel = GrpcChannel.ForAddress(gradingUrl);
var grading = new GradingService.GradingServiceClient(channel);
var notifications = new NotificationService.NotificationServiceClient(channel);

Console.WriteLine($"Submission API: {apiUrl}");
Console.WriteLine($"Grading gRPC:   {gradingUrl}");

const string longAnswer = "gRPC dung hop dong .proto de tao client stub va server stub. Protobuf ma hoa du lieu gon, con HTTP/2 ho tro goi RPC va streaming hai chieu.";
var first = await SubmitAsync(new SubmitAssignmentRequest(1, "SV001", longAnswer));
Console.WriteLine($"POST SV001 -> submission {first.SubmissionId}, score {first.Score}");
var otherStudent = await SubmitAsync(new SubmitAssignmentRequest(1, "SV002", "ok"));
Console.WriteLine($"POST SV002 -> submission {otherStudent.SubmissionId}, score {otherStudent.Score}");

// Start both streams before submitting the next item so each receives the live event.
using var streamDeadline = new CancellationTokenSource(TimeSpan.FromSeconds(8));
using var gradeWatch = grading.WatchSubmissions(
    new WatchSubmissionsRequest { StudentId = "SV001" }, cancellationToken: streamDeadline.Token);
using var notificationWatch = notifications.WatchNotifications(
    new WatchNotificationsRequest { StudentId = "SV001" }, cancellationToken: streamDeadline.Token);
var nextGrade = gradeWatch.ResponseStream.MoveNext(streamDeadline.Token);
var nextNotification = notificationWatch.ResponseStream.MoveNext(streamDeadline.Token);
await Task.Delay(300); // Let both streaming RPCs register at the server before publishing.

var shortAnswer = await SubmitAsync(new SubmitAssignmentRequest(1, "SV001", "ok"));
Console.WriteLine($"POST SV001 -> submission {shortAnswer.SubmissionId}, score {shortAnswer.Score}");

if (await nextGrade)
    Console.WriteLine($"WatchSubmissions: submission {gradeWatch.ResponseStream.Current.SubmissionId}, score {gradeWatch.ResponseStream.Current.Score}");
if (await nextNotification)
    Console.WriteLine($"WatchNotifications: {notificationWatch.ResponseStream.Current.Kind}: {notificationWatch.ResponseStream.Current.Message}");

var history = await grading.GetSubmissionHistoryAsync(new HistoryRequest { StudentId = "SV001" });
Console.WriteLine($"GetSubmissionHistory(SV001): {history.Records.Count} records");
foreach (var record in history.Records)
    Console.WriteLine($"  #{record.SubmissionId}: {record.Score} points at {record.GradedAt}");

var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);
long jsonRequestBytes = 0, jsonReplyBytes = 0, protobufRequestBytes = 0, protobufReplyBytes = 0;
var jsonTimer = Stopwatch.StartNew();
for (var i = 0; i < 100; i++)
{
    var request = new SubmitAssignmentRequest(1, "SV001", longAnswer);
    jsonRequestBytes += JsonSerializer.SerializeToUtf8Bytes(request, jsonOptions).Length;
    using var response = await http.PostAsJsonAsync("/api/submissions", request);
    var body = await response.Content.ReadAsByteArrayAsync();
    if (!response.IsSuccessStatusCode)
        throw new InvalidOperationException($"JSON benchmark request failed: {(int)response.StatusCode}");
    jsonReplyBytes += body.Length;
}
jsonTimer.Stop();

var protobufTimer = Stopwatch.StartNew();
for (var i = 0; i < 100; i++)
{
    var request = new GradeSubmissionRequest
    {
        SubmissionId = 2001 + i,
        AssignmentId = 1,
        StudentId = "SV001",
        AnswerText = longAnswer
    };
    protobufRequestBytes += request.CalculateSize();
    var reply = await grading.GradeSubmissionAsync(request, deadline: DateTime.UtcNow.AddSeconds(3));
    protobufReplyBytes += reply.CalculateSize();
}
protobufTimer.Stop();

Console.WriteLine("100-call comparison (serialized application payload; excludes HTTP/2 headers/framing):");
Console.WriteLine($"  JSON API: {jsonRequestBytes + jsonReplyBytes:N0} B total ({jsonRequestBytes:N0} B request + {jsonReplyBytes:N0} B reply), {jsonTimer.ElapsedMilliseconds} ms");
Console.WriteLine($"  gRPC:     {protobufRequestBytes + protobufReplyBytes:N0} B total ({protobufRequestBytes:N0} B request + {protobufReplyBytes:N0} B reply), {protobufTimer.ElapsedMilliseconds} ms");

async Task<SubmissionResult> SubmitAsync(SubmitAssignmentRequest request)
{
    using var response = await http.PostAsJsonAsync("/api/submissions", request);
    var body = await response.Content.ReadAsStringAsync();
    if (!response.IsSuccessStatusCode)
        throw new InvalidOperationException($"Submission API returned {(int)response.StatusCode}: {body}");
    return JsonSerializer.Deserialize<SubmissionResult>(body, new JsonSerializerOptions(JsonSerializerDefaults.Web))
        ?? throw new InvalidOperationException("Submission API returned an empty response.");
}

sealed record SubmitAssignmentRequest(int AssignmentId, string StudentId, string AnswerText);
sealed record SubmissionResult(int SubmissionId, int Score, string Feedback, string Grader);
