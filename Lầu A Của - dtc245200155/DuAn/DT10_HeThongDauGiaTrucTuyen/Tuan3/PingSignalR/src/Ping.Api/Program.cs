using Microsoft.AspNetCore.SignalR;

var builder = WebApplication.CreateBuilder(args);

// Buoc 2: Dang ky dich vu SignalR vao DI (phai dat TRUOC builder.Build())
builder.Services.AddSignalR();

var app = builder.Build();

app.MapGet("/", () => Results.Ok(
    new { service = "PingApi", status = "running" }));

// Buoc 2: Anh xa hub vao tuyen /hubs/ping
app.MapHub<PingHub>("/hubs/ping");

app.Run();

// Buoc 3 & 5 & 6: PingHub ho tro Caller, All, Group va vong doi ket noi
sealed class PingHub : Hub
{
    public async Task Echo(string message)
    {
        await Clients.Caller.SendAsync("EchoResponse", $"Echo: {message}");
    }

    public async Task Broadcast(string message)
        => await Clients.All.SendAsync("BroadcastMessage", message);

    public async Task JoinGroup(string groupName)
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, groupName);
        var shortId = Context.ConnectionId[..Math.Min(8, Context.ConnectionId.Length)];
        await Clients.Group(groupName).SendAsync("GroupMessage",
            $"{shortId} da tham gia nhom {groupName}");
    }

    public async Task SendToGroup(string groupName, string message)
        => await Clients.Group(groupName).SendAsync("GroupMessage", message);

    public override async Task OnConnectedAsync()
    {
        var shortId = Context.ConnectionId[..Math.Min(8, Context.ConnectionId.Length)];
        Console.WriteLine($"[Hub] + {shortId} ket noi");
        await Clients.All.SendAsync("SystemMessage",
            $"Client {shortId} da ket noi.");
        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? ex)
    {
        var shortId = Context.ConnectionId[..Math.Min(8, Context.ConnectionId.Length)];
        Console.WriteLine($"[Hub] - {shortId} ngat");
        await Clients.All.SendAsync("SystemMessage",
            $"Client {shortId} da ngat ket noi.");
        await base.OnDisconnectedAsync(ex);
    }
}
