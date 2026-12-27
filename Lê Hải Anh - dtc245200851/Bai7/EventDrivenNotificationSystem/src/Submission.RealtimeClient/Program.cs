using System.Net;
using System.Net.Http.Json;
using EduSubmit.Contracts;
using Microsoft.AspNetCore.SignalR.Client;

var api=args.ElementAtOrDefault(0)?.TrimEnd('/')??"http://localhost:5200";
var noti=args.ElementAtOrDefault(1)?.TrimEnd('/')??"http://localhost:5300";
using var http=new HttpClient {BaseAddress=new Uri(api),Timeout=TimeSpan.FromSeconds(20)};
await using var connection=new HubConnectionBuilder().WithUrl($"{noti}/hubs/submissions").WithAutomaticReconnect().Build();
var received=new TaskCompletionSource<SubmissionNotification>(TaskCreationOptions.RunContinuationsAsynchronously);
var watched=0;
connection.On<SubmissionNotification>("SubmissionGraded",item=>
{
    if(item.SubmissionId!=Volatile.Read(ref watched))return;
    Console.WriteLine($"{StudentInfo.Tag} SignalR: submission {item.SubmissionId} da cham xong, score={item.Score}, status={item.Status}");
    received.TrySetResult(item);
});
connection.Reconnected+=async _=>{var id=Volatile.Read(ref watched);if(id>0)await connection.InvokeAsync("WatchSubmission",id);};
await connection.StartAsync();
Console.WriteLine($"{StudentInfo.Tag} Da ket noi SignalR: {noti}/hubs/submissions");
using var response=await http.PostAsJsonAsync("/api/submissions",new SubmitAssignmentRequest(1,StudentInfo.Mssv,
    "Pub/sub giup worker phat su kien ma khong can biet dich vu nao se nhan."));
if(response.StatusCode!=HttpStatusCode.Accepted){Console.WriteLine($"{StudentInfo.Tag} Nop bai that bai: {(int)response.StatusCode}");Environment.ExitCode=1;return;}
var accepted=(await response.Content.ReadFromJsonAsync<SubmissionAcceptedResponse>())!;
Volatile.Write(ref watched,accepted.SubmissionId);
Console.WriteLine($"{StudentInfo.Tag} Da nop submission {watched}, status={accepted.Status}");
await connection.InvokeAsync("WatchSubmission",watched);
Console.WriteLine($"{StudentInfo.Tag} Dang theo doi submission:{watched}, cho toi da 15 giay...");
// Close the POST-to-group race using the notification read model (SignalR itself is not durable).
using(var cached=await http.GetAsync($"{noti}/api/submissions/{watched}/notifications"))
    if(cached.IsSuccessStatusCode && await cached.Content.ReadFromJsonAsync<SubmissionNotification>() is {} item)
    {Console.WriteLine($"{StudentInfo.Tag} REST fallback: submission {item.SubmissionId}, score={item.Score}");received.TrySetResult(item);}
try {await received.Task.WaitAsync(TimeSpan.FromSeconds(15));}
catch(TimeoutException){Console.WriteLine($"{StudentInfo.Tag} Qua thoi gian cho thong bao SubmissionGraded (15 giay).");Environment.ExitCode=2;}
