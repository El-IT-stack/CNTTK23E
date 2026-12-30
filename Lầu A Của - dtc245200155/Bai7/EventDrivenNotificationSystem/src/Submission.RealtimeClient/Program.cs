using System.Net;
using System.Net.Http.Json;
using System.Text;
using EduSubmit.Contracts;
using Microsoft.AspNetCore.SignalR.Client;

Console.OutputEncoding = Encoding.UTF8;

var submissionApiUrl = args.Length > 0 ? args[0].TrimEnd('/') : "http://localhost:5200";
var notificationApiUrl = args.Length > 1 ? args[1].TrimEnd('/') : "http://localhost:5300";
var answerText = args.Length > 2
    ? args[2]
    : $"Bai nop thuc hanh Bai 7 Event-Driven & Pub/Sub voi RabbitMQ va SignalR cua sinh vien {StudentInfo.FullName} ({StudentInfo.Mssv}), do dai tren 80 ky tu de dat 10 diem.";

Console.WriteLine($"[RealtimeClient] SV: {StudentInfo.FullName} | MSSV: {StudentInfo.Mssv}");

using var http = new HttpClient { BaseAddress = new Uri(submissionApiUrl) };

// 1. Kết nối SignalR đến Notification.Api (cổng 5300)
await using var connection = new HubConnectionBuilder()
    .WithUrl($"{notificationApiUrl}/hubs/submissions")
    .WithAutomaticReconnect()
    .Build();

var gradedTcs = new TaskCompletionSource<SubmissionNotification>(TaskCreationOptions.RunContinuationsAsynchronously);

// 2. Đăng ký lắng nghe sự kiện SubmissionGraded
connection.On<SubmissionNotification>("SubmissionGraded", notification =>
{
    Console.WriteLine($"[SignalR] Nhan SubmissionGraded -> SubmissionId=#{notification.SubmissionId} | SV={notification.StudentId} | Status={notification.Status} | Score={notification.Score}/10");
    Console.WriteLine($"[SignalR] Thong diep: {notification.Message}");
    gradedTcs.TrySetResult(notification);
});

await connection.StartAsync();
Console.WriteLine($"[RealtimeClient] Da ket noi SignalR toi {notificationApiUrl}/hubs/submissions (ConnectionId={connection.ConnectionId?[..8]}).");

// 3. Gửi POST bài nộp đến Submission.Api (cổng 5200)
var request = new SubmitAssignmentRequest(
    AssignmentId: 7,
    StudentId: StudentInfo.Mssv,
    AnswerText: answerText);

var postResponse = await http.PostAsJsonAsync("/api/submissions", request);
if (postResponse.StatusCode != HttpStatusCode.Accepted)
{
    Console.WriteLine($"[RealtimeClient] LOI nop bai: HTTP {(int)postResponse.StatusCode} - {await postResponse.Content.ReadAsStringAsync()}");
    return;
}

// 4. Nhận mã SubmissionId
var accepted = await postResponse.Content.ReadFromJsonAsync<SubmissionAcceptedResponse>();
Console.WriteLine($"[REST] Da nop bai thanh cong -> SubmissionId=#{accepted!.SubmissionId} | Trang thai ban dau: {accepted.Status} | StatusUrl={accepted.StatusUrl}");

// 5. Gọi WatchSubmission với đúng mã bài vừa nhận
await connection.InvokeAsync("WatchSubmission", accepted.SubmissionId);
Console.WriteLine($"[SignalR] Da goi WatchSubmission({accepted.SubmissionId}). Dang cho ket qua cham (toi da 15 giay)...");

// 6. Chờ thông báo tối đa 15 giây
var completed = await Task.WhenAny(gradedTcs.Task, Task.Delay(TimeSpan.FromSeconds(15)));
if (completed == gradedTcs.Task)
{
    var result = await gradedTcs.Task;
    Console.WriteLine($"[KET QUA] Hoan tat! MSSV={result.StudentId} | SubmissionId=#{result.SubmissionId} | Status={result.Status} | Score={result.Score}/10");
}
else
{
    Console.WriteLine($"[TIMEOUT] Het thoi gian cho 15 giay nhung khong nhan duoc thong bao SignalR cho SubmissionId=#{accepted.SubmissionId}!");
}
