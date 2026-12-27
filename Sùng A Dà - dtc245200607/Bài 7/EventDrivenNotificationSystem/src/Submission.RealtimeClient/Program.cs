using System.Net;
using System.Net.Http.Json;
using EduSubmit.Contracts;
using Microsoft.AspNetCore.SignalR.Client;
var api=args.ElementAtOrDefault(0)??"http://localhost:5200"; var notify=args.ElementAtOrDefault(1)??"http://localhost:5300";
using var http=new HttpClient{BaseAddress=new Uri(api)};
await using var hub=new HubConnectionBuilder().WithUrl($"{notify}/hubs/submissions").WithAutomaticReconnect().Build();
var done=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
hub.On<SubmissionNotification>("SubmissionGraded",n=>{Console.WriteLine($"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] SignalR: submission {n.SubmissionId} da cham xong, score={n.Score}");done.TrySetResult();});
await hub.StartAsync();
var response=await http.PostAsJsonAsync("/api/submissions",new SubmitAssignmentRequest(1,StudentInfo.Mssv,"Pub/sub giup worker phat su kien ma khong can biet dich vu nao se nhan."));
if(response.StatusCode!=HttpStatusCode.Accepted){Console.WriteLine($"Nop bai that bai: {(int)response.StatusCode}");return;}
var accepted=(await response.Content.ReadFromJsonAsync<SubmissionAcceptedResponse>())!;
await hub.InvokeAsync("WatchSubmission",accepted.SubmissionId);
Console.WriteLine($"{StudentInfo.Tag} Da nop submission {accepted.SubmissionId}, status={accepted.Status}; dang cho SignalR.");
if(await Task.WhenAny(done.Task,Task.Delay(TimeSpan.FromSeconds(15)))!=done.Task) Console.WriteLine("Qua thoi gian cho thong bao SubmissionGraded.");
