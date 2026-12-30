using System.Net;
using System.Net.Http.Json;
using EduSubmit.Contracts;
using Microsoft.AspNetCore.SignalR.Client;

var api = args.Length > 0 ? args[0].TrimEnd('/') : "http://localhost:5200";
var notifications = args.Length > 1 ? args[1].TrimEnd('/') : "http://localhost:5300";
using var http = new HttpClient { BaseAddress = new Uri(api) };
await using var connection = new HubConnectionBuilder().WithUrl($"{notifications}/hubs/submissions")
    .WithAutomaticReconnect().Build();
var completion = new TaskCompletionSource<SubmissionNotification>(TaskCreationOptions.RunContinuationsAsynchronously);
int expectedId = 0;
connection.On<SubmissionNotification>("SubmissionGraded", notification =>
{
    if (notification.SubmissionId != expectedId) return;
    Console.WriteLine($"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] SignalR: submission {notification.SubmissionId} da cham xong, score={notification.Score}");
    completion.TrySetResult(notification);
});
await connection.StartAsync();
Console.WriteLine($"{StudentInfo.Tag} Da ket noi SignalR: {notifications}/hubs/submissions");
var request = new SubmitAssignmentRequest(1, StudentInfo.Mssv,
    "Pub/sub giup worker phat su kien ma khong can biet dich vu nao se nhan.");
var response = await http.PostAsJsonAsync("/api/submissions", request);
if (response.StatusCode != HttpStatusCode.Accepted)
{
    Console.WriteLine($"{StudentInfo.Tag} Nop bai that bai: {(int)response.StatusCode}");
    return;
}
var accepted = await response.Content.ReadFromJsonAsync<SubmissionAcceptedResponse>() ?? throw new InvalidOperationException();
expectedId = accepted.SubmissionId;
Console.WriteLine($"{StudentInfo.Tag} Da nop submission {expectedId}, status={accepted.Status}");
await connection.InvokeAsync("WatchSubmission", expectedId);
Console.WriteLine($"{StudentInfo.Tag} Dang theo doi submission:{expectedId}, cho toi da 15 giay...");
if (await Task.WhenAny(completion.Task, Task.Delay(TimeSpan.FromSeconds(15))) != completion.Task)
    Console.WriteLine($"{StudentInfo.Tag} Qua thoi gian cho thong bao SubmissionGraded.");
