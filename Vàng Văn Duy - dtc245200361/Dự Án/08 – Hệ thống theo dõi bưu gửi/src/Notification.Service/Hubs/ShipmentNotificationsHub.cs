using Microsoft.AspNetCore.SignalR;

namespace Notification.Service.Hubs;

public sealed class ShipmentNotificationsHub : Hub
{
    public Task WatchShipment(string trackingCode)
    {
        if (string.IsNullOrWhiteSpace(trackingCode))
        {
            throw new HubException("Tracking code is required.");
        }

        return Groups.AddToGroupAsync(Context.ConnectionId, trackingCode.Trim().ToUpperInvariant());
    }
}
