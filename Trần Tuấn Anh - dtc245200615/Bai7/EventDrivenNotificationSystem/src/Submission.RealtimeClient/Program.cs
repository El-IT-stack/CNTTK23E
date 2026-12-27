using EduSubmit.Contracts;
using Microsoft.AspNetCore.SignalR.Client;
using System.Net.Http.Json;

var api = args.FirstOrDefault() ?? "http://localhost:5200";
var hub = new HubConnectionBuilder().WithUrl("http://localhost:5300/hubs/submissions").WithAutomaticReconnect().Build();
hub.On<SubmissionNotification>("SubmissionGraded", n => Console.WriteLine($"{StudentInfo.Tag} SignalR: submission {n.SubmissionId} da cham xong, score={n.Score}"));
await hub.StartAsync();
using var http = new HttpClient();
var accepted = await http.PostAsJsonAsync($"{api}/api/submissions", new SubmitAssignmentRequest(1, StudentInfo.Mssv, "Su kien pub sub ket noi cac dich vu phan tan bang RabbitMQ exchange."));
accepted.EnsureSuccessStatusCode();
var response = (await accepted.Content.ReadFromJsonAsync<SubmissionAcceptedResponse>())!;
await hub.InvokeAsync("WatchSubmission", response.SubmissionId);
Console.WriteLine($"Da nop {response.SubmissionId}; dang doi thong bao. Nhan Ctrl+C de thoat.");
await Task.Delay(Timeout.InfiniteTimeSpan);
