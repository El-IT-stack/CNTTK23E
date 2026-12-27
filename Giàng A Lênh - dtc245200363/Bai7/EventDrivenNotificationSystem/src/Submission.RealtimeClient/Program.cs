using System.Net;
using System.Net.Http.Json;
using EduSubmit.Contracts;
using Microsoft.AspNetCore.SignalR.Client;

var apiUrl = args.Length > 0 ? args[0].TrimEnd('/') : "http://localhost:5200";
var notiUrl = args.Length > 1 ? args[1].TrimEnd('/') : "http://localhost:5300";
using var http = new HttpClient { BaseAddress = new Uri(apiUrl) };
await using var connection = new HubConnectionBuilder().WithUrl($"{notiUrl}/hubs/submissions").WithAutomaticReconnect().Build();
var graded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
connection.On<SubmissionNotification>("SubmissionGraded", notification =>
{
    Console.WriteLine($"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] SignalR: submission {notification.SubmissionId} da cham xong, score={notification.Score}");
    graded.TrySetResult();
});
await connection.StartAsync();
Console.WriteLine($"{StudentInfo.Tag} Da ket noi SignalR: {notiUrl}/hubs/submissions");
var request = new SubmitAssignmentRequest(1, StudentInfo.Mssv, "Pub/sub giup worker phat su kien ma khong can biet dich vu nao se nhan.");
var response = await http.PostAsJsonAsync("/api/submissions", request);
if (response.StatusCode != HttpStatusCode.Accepted)
{
    Console.WriteLine($"{StudentInfo.Tag} Nop bai that bai: {(int)response.StatusCode} {response.StatusCode}");
    return;
}
var accepted = await response.Content.ReadFromJsonAsync<SubmissionAcceptedResponse>();
Console.WriteLine($"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] Da nop submission {accepted!.SubmissionId}, status={accepted.Status}");
await connection.InvokeAsync("WatchSubmission", accepted.SubmissionId);
Console.WriteLine($"{StudentInfo.Tag} Dang theo doi submission:{accepted.SubmissionId}, cho toi da 15 giay...");
var finished = await Task.WhenAny(graded.Task, Task.Delay(TimeSpan.FromSeconds(15)));
if (finished != graded.Task) Console.WriteLine($"{StudentInfo.Tag} Qua thoi gian cho thong bao SubmissionGraded.");
