using System.Net.Http.Json;
using EduSubmit.Contracts;
using Microsoft.AspNetCore.SignalR.Client;

const string submissionApiUrl = "http://localhost:5200";
const string notificationHubUrl = "http://localhost:5300/hubs/submissions";

Console.WriteLine($"{StudentInfo.Tag} Submission.RealtimeClient dang ket noi toi {notificationHubUrl}...");

var receivedTcs = new TaskCompletionSource<SubmissionNotification>(TaskCreationOptions.RunContinuationsAsynchronously);

await using var hubConnection = new HubConnectionBuilder()
    .WithUrl(notificationHubUrl)
    .WithAutomaticReconnect()
    .Build();

hubConnection.On<SubmissionNotification>("SubmissionGraded", notification =>
{
    Console.WriteLine();
    Console.WriteLine(
        $"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] SignalR: submission {notification.SubmissionId} da cham xong, score={notification.Score}");
    Console.WriteLine($"  Status       : {notification.Status}");
    Console.WriteLine($"  StudentId    : {notification.StudentId}");
    Console.WriteLine($"  Feedback     : {notification.Feedback}");
    Console.WriteLine($"  GradedAt     : {notification.GradedAt:yyyy-MM-dd HH:mm:ss zzz}");
    receivedTcs.TrySetResult(notification);
});

await hubConnection.StartAsync();
Console.WriteLine($"{StudentInfo.Tag} Da ket noi SignalR Hub thanh cong (ConnectionId={hubConnection.ConnectionId}).");

using var http = new HttpClient { BaseAddress = new Uri(submissionApiUrl) };

var request = new SubmitAssignmentRequest(
    AssignmentId: 101,
    StudentId: StudentInfo.Mssv,
    AnswerText: "Kien truc huong su kien ket hop RabbitMQ va SignalR giup tach roi Submission.Api, Grading.Worker va Notification.Api, dong thoi day ket qua cham diem realtime cho sinh vien.");

Console.WriteLine($"{StudentInfo.Tag} Dang gui POST {submissionApiUrl}/api/submissions...");
var httpResponse = await http.PostAsJsonAsync("/api/submissions", request);
httpResponse.EnsureSuccessStatusCode();

var accepted = await httpResponse.Content.ReadFromJsonAsync<SubmissionAcceptedResponse>();
if (accepted is null)
{
    Console.WriteLine($"{StudentInfo.Tag} Khong doc duoc phan hoi 202 Accepted.");
    return;
}

Console.WriteLine(
    $"{StudentInfo.Tag} Nhan HTTP {(int)httpResponse.StatusCode} {httpResponse.StatusCode}: SubmissionId=#{accepted.SubmissionId}, Status={accepted.Status}");

await hubConnection.InvokeAsync("WatchSubmission", accepted.SubmissionId);
Console.WriteLine($"{StudentInfo.Tag} Da dang ky theo doi group 'submission:{accepted.SubmissionId}'. Dang cho ket qua cham (toi da 15s)...");

var completedTask = await Task.WhenAny(receivedTcs.Task, Task.Delay(TimeSpan.FromSeconds(15)));
if (completedTask != receivedTcs.Task)
{
    Console.WriteLine($"{StudentInfo.Tag} Het thoi gian cho (15s) ma chua nhan duoc su kien SubmissionGraded. Hay kiem tra Grading.Worker va Notification.Api.");
}

await hubConnection.StopAsync();
Console.WriteLine($"{StudentInfo.Tag} Da ngat ket noi SignalR.");
