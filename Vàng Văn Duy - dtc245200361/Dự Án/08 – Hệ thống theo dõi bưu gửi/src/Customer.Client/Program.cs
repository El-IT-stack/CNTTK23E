using Microsoft.AspNetCore.SignalR.Client;

if (args.Length != 2)
{
    Console.Error.WriteLine("Usage: dotnet run -- <notification-service-url> <tracking-code>");
    return 1;
}

var serviceUrl = args[0].TrimEnd('/');
var trackingCode = args[1].Trim().ToUpperInvariant();

await using var connection = new HubConnectionBuilder()
    .WithUrl($"{serviceUrl}/hubs/notifications")
    .WithAutomaticReconnect()
    .Build();

connection.On<ShipmentNotification>("ShipmentUpdated", notification =>
{
    Console.WriteLine(
        $"{notification.OccurredAt:O} | {notification.TrackingCode} | {notification.Status} | {notification.Location} | {notification.Description}");
});

connection.Reconnected += async _ =>
{
    Console.WriteLine("Reconnected; subscribing to shipment updates again.");
    await connection.InvokeAsync("WatchShipment", trackingCode);
};

await connection.StartAsync();
await connection.InvokeAsync("WatchShipment", trackingCode);
Console.WriteLine($"Watching {trackingCode}. Press Ctrl+C to exit.");

await Task.Delay(Timeout.InfiniteTimeSpan);
return 0;

sealed record ShipmentNotification(
    string TrackingCode,
    string SenderName,
    string RecipientName,
    string Status,
    string Location,
    string? Description,
    DateTimeOffset OccurredAt);
