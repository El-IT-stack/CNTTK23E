using System.Net.Http.Json;
using EduSubmit.Contracts;
using Microsoft.AspNetCore.SignalR.Client;

const string submissionApiBaseUrl = "http://localhost:5200";
const string notificationHubUrl = "http://localhost:5300/hubs/submissions";

var receivedTcs = new TaskCompletionSource<SubmissionNotification>(TaskCreationOptions.RunContinuationsAsynchronously);
var expectedSubmissionId = 0;

await using var connection = new HubConnectionBuilder()
    .WithUrl(notificationHubUrl)
    .WithAutomaticReconnect()
    .Build();

connection.On<SubmissionNotification>("SubmissionGraded", notification =>
{
    Console.WriteLine($"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] SignalR nhan thong bao:");
    Console.WriteLine($"  SubmissionId : {notification.SubmissionId}");
    Console.WriteLine($"  StudentId    : {notification.StudentId}");
    Console.WriteLine($"  Assignment   : {notification.AssignmentCode}");
    Console.WriteLine($"  Score        : {notification.Score}/10");
    Console.WriteLine($"  Status       : {notification.Status}");
    Console.WriteLine($"  Feedback     : {notification.Feedback}");

    if (expectedSubmissionId == 0 || notification.SubmissionId == expectedSubmissionId)
    {
        receivedTcs.TrySetResult(notification);
    }
});

await connection.StartAsync();
Console.WriteLine($"{StudentInfo.Tag} Da ket noi SignalR: {notificationHubUrl}");

var request = new SubmitAssignmentRequest(
    StudentId: StudentInfo.Mssv,
    AssignmentCode: "BAI7-RMQ",
    AnswerText: "Day la bai lam thuc hanh Bai 7 ve kien truc Event-driven va mo hinh Pub/Sub su dung RabbitMQ ket hop SignalR de day thong bao thoi gian thuc.");

using var http = new HttpClient { BaseAddress = new Uri(submissionApiBaseUrl) };
var response = await http.PostAsJsonAsync("/api/submissions", request);
Console.WriteLine($"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] POST /api/submissions -> {(int)response.StatusCode} {response.StatusCode}");
response.EnsureSuccessStatusCode();

var accepted = await response.Content.ReadFromJsonAsync<SubmissionAcceptedResponse>();
if (accepted is null)
{
    Console.WriteLine($"{StudentInfo.Tag} Khong doc duoc phan hoi 202 Accepted.");
    Environment.ExitCode = 1;
    return;
}

expectedSubmissionId = accepted.SubmissionId;
Console.WriteLine($"{StudentInfo.Tag} Da nop bai #{accepted.SubmissionId} | Trang thai: {accepted.Status}");

await connection.InvokeAsync("WatchSubmission", accepted.SubmissionId);
Console.WriteLine($"{StudentInfo.Tag} Dang cho ket qua cham diem cho submission:{accepted.SubmissionId} (toi da 15 giay)...");

var timeoutTask = Task.Delay(TimeSpan.FromSeconds(15));
var completedTask = await Task.WhenAny(receivedTcs.Task, timeoutTask);

if (completedTask == receivedTcs.Task)
{
    Console.WriteLine($"{StudentInfo.Tag} HOAN TAT: Da nhan thong bao realtime thanh cong!");
}
else
{
    Console.WriteLine($"{StudentInfo.Tag} TIMEOUT: Qua 15 giay van chua nhan duoc thong bao SignalR cho #{accepted.SubmissionId}.");
    Environment.ExitCode = 1;
}
