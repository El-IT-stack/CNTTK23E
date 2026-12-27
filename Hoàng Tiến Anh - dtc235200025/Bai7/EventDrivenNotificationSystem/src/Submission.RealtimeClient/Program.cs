using System.Net;
using System.Net.Http.Json;
using EduSubmit.Contracts;
using Microsoft.AspNetCore.SignalR.Client;

var api = args.Length > 0 ? args[0].TrimEnd('/') : "http://localhost:5200";
var noti = args.Length > 1 ? args[1].TrimEnd('/') : "http://localhost:5300";
using var http = new HttpClient { BaseAddress = new Uri(api) };
await using var connection = new HubConnectionBuilder().WithUrl($"{noti}/hubs/submissions").WithAutomaticReconnect().Build();
var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
int? watchedId = null;
connection.On<SubmissionNotification>("SubmissionGraded", notification =>
{
    if (notification.SubmissionId != watchedId) return;
    Console.WriteLine($"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] SignalR: submission {notification.SubmissionId} da cham xong, score={notification.Score}");
    finished.TrySetResult();
});
connection.Reconnected += async _ =>
{
    if (watchedId is { } id) await connection.InvokeAsync("WatchSubmission", id);
};
await connection.StartAsync();
Console.WriteLine($"{StudentInfo.Tag} Da ket noi SignalR: {noti}/hubs/submissions");
var response = await http.PostAsJsonAsync("/api/submissions", new SubmitAssignmentRequest(1, StudentInfo.Mssv,
    "Pub/sub giup worker phat su kien ma khong can biet dich vu nao se nhan."));
if (response.StatusCode != HttpStatusCode.Accepted)
{
    Console.Error.WriteLine($"Nop bai that bai: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
    Environment.ExitCode = 1;
    return;
}
var accepted = await response.Content.ReadFromJsonAsync<SubmissionAcceptedResponse>() ?? throw new InvalidOperationException("Thieu response");
watchedId = accepted.SubmissionId;
Console.WriteLine($"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] Da nop submission {watchedId}, status={accepted.Status}");
await connection.InvokeAsync("WatchSubmission", watchedId.Value);
Console.WriteLine($"{StudentInfo.Tag} Dang theo doi submission:{watchedId}, cho toi da 15 giay...");
// Demo chờ push thật để PT3 có thể quan sát timeout; không dùng polling thay thế SignalR.
if (await Task.WhenAny(finished.Task, Task.Delay(TimeSpan.FromSeconds(15))) != finished.Task)
{
    Console.WriteLine($"{StudentInfo.Tag} Qua thoi gian cho thong bao SubmissionGraded.");
    Environment.ExitCode = 2;
}
