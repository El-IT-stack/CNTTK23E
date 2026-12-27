using System.Net.Http.Json;
using EduSubmit.Contracts;
using Microsoft.AspNetCore.SignalR.Client;

var api = args.FirstOrDefault() ?? "http://localhost:5200";
var noti = args.Skip(1).FirstOrDefault() ?? "http://localhost:5300";
using var http = new HttpClient();
await using var hub = new HubConnectionBuilder().WithUrl($"{noti}/hubs/submissions").WithAutomaticReconnect().Build();
var completed = new TaskCompletionSource<SubmissionNotification>(TaskCreationOptions.RunContinuationsAsynchronously);
hub.On<SubmissionNotification>("SubmissionGraded", n => { Console.WriteLine($"{StudentInfo.Tag} Submission {n.SubmissionId} da cham xong: {n.Score}/10"); completed.TrySetResult(n); });
await hub.StartAsync();
var id = StudentInfo.SubmissionIdBase + 1;
await hub.InvokeAsync("WatchSubmission", id);
Console.WriteLine($"{StudentInfo.Tag} Da dang ky SignalR truoc khi nop bai {id}");
var response = await http.PostAsJsonAsync($"{api}/api/submissions", new SubmitAssignmentRequest(1, StudentInfo.Mssv, "Su kien la mot su that da xay ra; publisher khong can biet ai dang nhan."));
response.EnsureSuccessStatusCode();
var accepted = await response.Content.ReadFromJsonAsync<SubmissionAcceptedResponse>();
if (accepted is null) throw new InvalidOperationException("API did not return a submission id.");
if (accepted.SubmissionId != id) { await hub.InvokeAsync("WatchSubmission", accepted.SubmissionId); Console.WriteLine($"Theo doi ma thuc te {accepted.SubmissionId}"); }
var result = await completed.Task.WaitAsync(TimeSpan.FromSeconds(30));
Console.WriteLine($"Ket qua: id={result.SubmissionId}, status={result.Status}, score={result.Score}");
