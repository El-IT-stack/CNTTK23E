using Microsoft.AspNetCore.SignalR.Client;

var serverUrl = args.Length > 0 && !args[0].StartsWith("--")
    ? args[0].TrimEnd('/')
    : "http://localhost:5200";
var name = args.Length > 1 && !args[1].StartsWith("--")
    ? args[1]
    : "Client";

var wrongHub = args.Contains("--wrong-hub", StringComparer.OrdinalIgnoreCase);
var wrongEvent = args.Contains("--wrong-event", StringComparer.OrdinalIgnoreCase);
var noWait = args.Contains("--no-wait", StringComparer.OrdinalIgnoreCase);

var hubPath = wrongHub ? "/hub/ping" : "/hubs/ping";
var echoEventName = wrongEvent ? "EchoRespone" : "EchoResponse";

// ① Xay dung ket noi toi hub voi WithAutomaticReconnect()
await using var connection = new HubConnectionBuilder()
    .WithUrl($"{serverUrl}{hubPath}")
    .WithAutomaticReconnect()
    .Build();

// ② Dang ky ham xu ly cho tung TEN thong diep TRUOC StartAsync()
connection.On<string>(echoEventName,
    msg => Console.WriteLine($"[Echo] {msg}"));

connection.On<string>("BroadcastMessage",
    m => Console.WriteLine($"[Broadcast] {m}"));

connection.On<string>("GroupMessage",
    m => Console.WriteLine($"[Group] {m}"));

connection.On<string>("SystemMessage",
    m => Console.WriteLine($"[System] {m}"));

// Vong doi ket noi (Buoc 6)
connection.Reconnecting += _ =>
{
    Console.WriteLine("[Lifecycle] Dang ket noi lai...");
    return Task.CompletedTask;
};

connection.Reconnected += async newId =>
{
    var shortNewId = newId?[..Math.Min(8, newId.Length)] ?? "unknown";
    Console.WriteLine($"[Lifecycle] Da ket noi lai: {shortNewId}");
    // Nhom gan voi ConnectionId cu -> vao lai nhom sau khi reconnect
    await connection.InvokeAsync("JoinGroup", "lop-hoc-01");
};

connection.Closed += _ =>
{
    Console.WriteLine("[Lifecycle] Ket noi da dong.");
    return Task.CompletedTask;
};

// ③ Mo ket noi: negotiate + chon WebSocket
await connection.StartAsync();
var shortConnId = connection.ConnectionId?[..Math.Min(8, connection.ConnectionId.Length)] ?? "";
Console.WriteLine($"{name} da ket noi den PingApi. ConnectionId: {shortConnId}");

// Buoc 4: Goi phuong thuc Echo tren hub
await connection.InvokeAsync("Echo", $"Xin chao SignalR tu {name}");

// Buoc 5: Tham gia nhom, gui vao nhom va phat rong Broadcast
await connection.InvokeAsync("JoinGroup", "lop-hoc-01");
await connection.InvokeAsync("SendToGroup", "lop-hoc-01", $"Thong bao nhom tu {name}");
await connection.InvokeAsync("Broadcast", $"Xin chao tat ca tu {name}");

Console.WriteLine("Dang cho thong diep... Nhan Enter de thoat.");
if (!noWait)
{
    Console.ReadLine();
}
else
{
    await Task.Delay(500);
}
