using CalcGrpc;
using Grpc.Core;
using Grpc.Net.Client;
using var channel=GrpcChannel.ForAddress(args.FirstOrDefault()??"http://localhost:5200");
var client=new Calculator.CalculatorClient(channel);
int passed=0;
void Check(bool ok,string name){if(!ok)throw new Exception("FAIL: "+name);Console.WriteLine("PASS: "+name);passed++;}
async Task Error(Func<Task> action,StatusCode expected){try{await action();throw new Exception("Expected "+expected);}catch(RpcException ex){Check(ex.StatusCode==expected,expected+": "+ex.Status.Detail);}}
try{
 Check((await client.AddAsync(new(){A=10,B=20},deadline:DateTime.UtcNow.AddSeconds(3))).Result==30,"Add = 30");
 Check((await client.SubtractAsync(new(){A=10,B=3})).Result==7,"Subtract = 7");
 Check((await client.MultiplyAsync(new(){A=7,B=8})).Result==56,"Multiply = 56");
 Check((await client.DivideAsync(new(){A=100,B=4})).Result==25,"Divide = 25");
 await Error(async()=>{await client.DivideAsync(new(){A=10,B=0});},StatusCode.InvalidArgument);
 await Error(async()=>{await client.AddAsync(new(){A=1,B=2},deadline:DateTime.UtcNow.AddMilliseconds(-1));},StatusCode.DeadlineExceeded);
 using var cts=new CancellationTokenSource();cts.Cancel();
 await Error(async()=>{await client.AddAsync(new(){A=1,B=2},cancellationToken:cts.Token);},StatusCode.Cancelled);
 Check((await client.SqrtAsync(new(){Value=16})).Result==4,"Sqrt(16) = 4");
 await Error(async()=>{await client.SqrtAsync(new(){Value=-4});},StatusCode.InvalidArgument);
 using(var call=client.MultiplicationTable(new(){Number=7,DelayMs=50},deadline:DateTime.UtcNow.AddSeconds(5))){int n=0;await foreach(var row in call.ResponseStream.ReadAllAsync()){n++;Check(row.Step==n&&row.Line==$"7 x {n} = {7*n}",row.Line);}Check(n==10,"10 stream rows");}
 await Error(async()=>{using var call=client.MultiplicationTable(new(){Number=10});await foreach(var row in call.ResponseStream.ReadAllAsync()){}},StatusCode.InvalidArgument);
 await Error(async()=>{using var call=client.MultiplicationTable(new(){Number=9,DelayMs=200},deadline:DateTime.UtcNow.AddMilliseconds(700));await foreach(var row in call.ResponseStream.ReadAllAsync())Console.WriteLine(row.Line);},StatusCode.DeadlineExceeded);
 await Error(async()=>{using var call=client.Countdown(new(){From=5},deadline:DateTime.UtcNow.AddMilliseconds(2500));await foreach(var row in call.ResponseStream.ReadAllAsync())Console.WriteLine("Countdown: "+row.Value);},StatusCode.DeadlineExceeded);
 Console.WriteLine($"ALL {passed} CALC CHECKS PASSED");return 0;
}catch(RpcException ex){Console.Error.WriteLine($"RPC {ex.StatusCode}: {ex.Status.Detail}");return 1;}
