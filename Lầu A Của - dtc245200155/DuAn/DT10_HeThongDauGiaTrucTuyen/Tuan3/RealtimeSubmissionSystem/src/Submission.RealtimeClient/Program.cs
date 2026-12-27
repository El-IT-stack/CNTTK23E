using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.SignalR.Client;

var apiBaseUrl = args.Length > 0 && !args[0].StartsWith("--")
    ? args[0].TrimEnd('/')
    : "http://localhost:5000";
var studentCode = args.Length > 1 && !args[1].StartsWith("--")
    ? args[1]
    : "SV001";

var wrongHub = args.Contains("--wrong-hub", StringComparer.OrdinalIgnoreCase);
var wrongEvent = args.Contains("--wrong-event", StringComparer.OrdinalIgnoreCase);
var lateWatch = args.Contains("--late-watch", StringComparer.OrdinalIgnoreCase);

var hubPath = wrongHub ? "/hub/submissions" : "/hubs/submissions";
var eventName = wrongEvent ? "SubmissionStatusChange" : "SubmissionStatusChanged";

// Kenh 1: REST
using var http = new HttpClient { BaseAddress = new Uri(apiBaseUrl) };

// Kenh 2: SignalR
await using var connection = new HubConnectionBuilder()
    .WithUrl($"{apiBaseUrl}{hubPath}")
    .WithAutomaticReconnect()
    .Build();

Guid? currentSubmissionId = null;
var gradedNotification = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

// ② Dang ky On<SubmissionStatusMessage> TRUOC StartAsync()
connection.On<SubmissionStatusMessage>(eventName, m =>
{
    var time = DateTime.Now.ToString("HH:mm:ss");
    Console.WriteLine($"Thong bao SignalR: {m.SubmissionId.ToString()[..8]}... -> {m.Status} luc {time}");
    if (m.Status == "graded")
    {
        gradedNotification.TrySetResult();
    }
});

// Vong doi ket noi
connection.Reconnecting += _ =>
{
    Console.WriteLine("[Lifecycle] Dang ket noi lai...");
    return Task.CompletedTask;
};

connection.Reconnected += async newId =>
{
    var shortId = newId?[..Math.Min(8, newId.Length)] ?? "unknown";
    Console.WriteLine($"[Lifecycle] Da ket noi lai: {shortId}");
    if (currentSubmissionId.HasValue)
    {
        await connection.InvokeAsync("WatchSubmission", currentSubmissionId.Value.ToString());
        var sync = await http.GetFromJsonAsync<SubmissionDto>($"/api/submissions/{currentSubmissionId.Value}");
        if (sync?.Status == "graded")
        {
            gradedNotification.TrySetResult();
        }
    }
};

// ③ Mo ket noi SignalR
await connection.StartAsync();
Console.WriteLine("Da ket noi SignalR.");

// ① REST: Lay danh sach bai tap va chon bai dang mo
var assignments = await http.GetFromJsonAsync<List<AssignmentDto>>("/api/assignments");
var selected = assignments?.FirstOrDefault(a => a.IsOpen);
if (selected is null)
{
    Console.WriteLine("Khong co bai tap dang mo.");
    return;
}
Console.WriteLine($"Chon bai tap: {selected.Id} - {selected.Title}");

// ② REST: Tao luot nop bang POST
var createResponse = await http.PostAsJsonAsync(
    $"/api/assignments/{selected.Id}/submissions",
    new CreateSubmissionRequest(studentCode, $"https://example.com/{studentCode}/signalr"));

if (createResponse.StatusCode != HttpStatusCode.Created)
{
    var err = await createResponse.Content.ReadFromJsonAsync<ApiError>();
    Console.WriteLine($"Loi tao luot nop ({(int)createResponse.StatusCode}): [{err?.Code}] {err?.Message}");
    return;
}

var created = await createResponse.Content.ReadFromJsonAsync<SubmissionDto>();
currentSubmissionId = created!.Id;
Console.WriteLine($"Da tao luot nop: {created.Id}");
Console.WriteLine($"Trang thai REST ban dau: {created.Status}");
Console.WriteLine("Dang cho thong bao trang thai tu may chu...");

// ③ Goi WatchSubmission(id) de vao nhom submission:{id}
if (lateWatch)
{
    await Task.Delay(TimeSpan.FromSeconds(4));
}
await connection.InvokeAsync("WatchSubmission", created.Id.ToString());

// ④ Cho thong bao graded voi Task.WhenAny (gioi han 10 giay)
var completed = await Task.WhenAny(gradedNotification.Task, Task.Delay(TimeSpan.FromSeconds(10)));
if (completed != gradedNotification.Task)
{
    Console.WriteLine("Qua thoi gian cho thong bao graded.");
}

// ⑤ Quy tac vang: GET REST de xac nhan trang thai cuoi cung
var latest = await http.GetFromJsonAsync<SubmissionDto>($"/api/submissions/{created.Id}");
Console.WriteLine($"Trang thai doc lai bang REST: {latest?.Status}");

record AssignmentDto(int Id, string Title, string Description, bool IsOpen);
record CreateSubmissionRequest(string StudentCode, string RepositoryUrl);
record SubmissionDto(
    Guid Id,
    int AssignmentId,
    string StudentCode,
    string RepositoryUrl,
    string Status,
    DateTimeOffset ReceivedAt,
    DateTimeOffset UpdatedAt);
record SubmissionStatusMessage(Guid SubmissionId, string Status, DateTimeOffset UpdatedAt);
record ApiError(string Code, string Message);
