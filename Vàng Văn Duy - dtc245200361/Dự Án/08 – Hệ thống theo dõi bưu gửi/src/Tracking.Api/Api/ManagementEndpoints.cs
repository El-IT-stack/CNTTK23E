using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Tracking.Api.Contracts;
using Tracking.Api.Data;
using Tracking.Api.Models;
using Tracking.Api.Services;

namespace Tracking.Api.Api;

public static class ManagementEndpoints
{
    public static void MapManagementEndpoints(this WebApplication app)
    {
        app.MapGet("/api/shipments", async (
            ClaimsPrincipal principal,
            TrackingDbContext database,
            CancellationToken cancellationToken) =>
        {
            var query = database.Shipments.AsNoTracking();
            if (!principal.IsInRole(UserRoles.Admin) && !principal.IsInRole(UserRoles.Manager))
            {
                var userId = AuthIdentity.GetUserId(principal);
                if (principal.IsInRole(UserRoles.Sender))
                {
                    query = query.Where(shipment => shipment.SenderUserId == userId);
                }
                else if (principal.IsInRole(UserRoles.Recipient))
                {
                    query = query.Where(shipment => shipment.RecipientUserId == userId);
                }
                else
                {
                    return Results.Forbid();
                }
            }

            var shipments = await query
                .Select(shipment => new ShipmentListItem(
                    shipment.TrackingCode,
                    shipment.SenderName,
                    shipment.RecipientName,
                    shipment.Origin,
                    shipment.Destination,
                    shipment.CurrentLocation,
                    shipment.Status,
                    shipment.CreatedAt,
                    shipment.UpdatedAt,
                    shipment.SenderUser == null ? null : shipment.SenderUser.Email,
                    shipment.RecipientUser == null ? null : shipment.RecipientUser.Email))
                .ToListAsync(cancellationToken);
            return Results.Ok(shipments.OrderByDescending(shipment => shipment.UpdatedAt));
        }).RequireAuthorization();

        app.MapPost("/api/shipments", async (
            CreateManagedShipmentRequest request,
            ClaimsPrincipal principal,
            TrackingDbContext database,
            TimeProvider timeProvider,
            CancellationToken cancellationToken) =>
        {
            var senderId = principal.IsInRole(UserRoles.Sender)
                ? AuthIdentity.GetUserId(principal)
                : request.SenderId;
            if (senderId is null || string.IsNullOrWhiteSpace(request.Origin)
                || string.IsNullOrWhiteSpace(request.Destination))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["shipment"] = ["Người gửi, người nhận, nơi gửi và nơi nhận là bắt buộc."]
                });
            }

            var sender = await database.UserAccounts.SingleOrDefaultAsync(
                user => user.Id == senderId && user.IsActive && user.Role == UserRoles.Sender,
                cancellationToken);
            var recipient = await database.UserAccounts.SingleOrDefaultAsync(
                user => user.Id == request.RecipientId && user.IsActive && user.Role == UserRoles.Recipient,
                cancellationToken);
            if (sender is null || recipient is null)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["accounts"] = ["Người gửi hoặc người nhận không tồn tại hoặc đã bị vô hiệu hóa."]
                });
            }

            var now = timeProvider.GetUtcNow();
            var origin = request.Origin.Trim();
            var trackingCode = $"PKG-{Guid.NewGuid():N}"[..16].ToUpperInvariant();
            var shipment = new Shipment
            {
                TrackingCode = trackingCode,
                SenderName = sender.DisplayName,
                RecipientName = recipient.DisplayName,
                SenderUserId = sender.Id,
                SenderUser = sender,
                RecipientUserId = recipient.Id,
                RecipientUser = recipient,
                Origin = origin,
                Destination = request.Destination.Trim(),
                CurrentLocation = origin,
                Status = ShipmentStatuses.Created,
                CreatedAt = now,
                UpdatedAt = now
            };
            ShipmentOperations.AddHistoryAndOutbox(
                database,
                shipment,
                ShipmentStatuses.Created,
                origin,
                "Tạo bưu gửi.",
                now);
            database.Shipments.Add(shipment);
            await database.SaveChangesAsync(cancellationToken);

            return Results.Created(
                $"/api/shipments/{trackingCode}",
                new ShipmentListItem(
                    trackingCode,
                    shipment.SenderName,
                    shipment.RecipientName,
                    shipment.Origin,
                    shipment.Destination,
                    shipment.CurrentLocation,
                    shipment.Status,
                    shipment.CreatedAt,
                    shipment.UpdatedAt,
                    sender.Email,
                    recipient.Email));
        }).RequireAuthorization(policy => policy.RequireRole(UserRoles.Sender, UserRoles.Manager, UserRoles.Admin));

        app.MapPost("/api/shipments/{trackingCode}/events", async (
            string trackingCode,
            AddShipmentEventRequest request,
            TrackingDbContext database,
            TimeProvider timeProvider,
            CancellationToken cancellationToken) =>
        {
            if (!ShipmentStatuses.All.Contains(request.Status, StringComparer.Ordinal)
                || string.IsNullOrWhiteSpace(request.Location))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["event"] = ["Trạng thái hoặc địa điểm không hợp lệ."]
                });
            }

            var shipment = await database.Shipments
                .SingleOrDefaultAsync(item => item.TrackingCode == trackingCode, cancellationToken);
            if (shipment is null)
            {
                return Results.NotFound();
            }
            if (shipment.Status == ShipmentStatuses.Delivered)
            {
                return Results.Conflict(new { message = "Bưu gửi đã giao không thể cập nhật." });
            }

            var occurredAt = request.OccurredAt?.ToUniversalTime() ?? timeProvider.GetUtcNow();
            var location = request.Location.Trim();
            var description = request.Description?.Trim();
            shipment.Status = request.Status;
            shipment.CurrentLocation = location;
            shipment.UpdatedAt = occurredAt;
            ShipmentOperations.AddHistoryAndOutbox(
                database,
                shipment,
                request.Status,
                location,
                description,
                occurredAt);
            await database.SaveChangesAsync(cancellationToken);

            return Results.Created(
                $"/api/shipments/{trackingCode}/history",
                new ShipmentHistoryResponse(trackingCode, request.Status, location, description, occurredAt));
        }).RequireAuthorization("ManagerOrAdmin");

        app.MapGet("/api/shipments/{trackingCode}/history", async (
            string trackingCode,
            ClaimsPrincipal principal,
            TrackingDbContext database,
            CancellationToken cancellationToken) =>
        {
            var shipment = await database.Shipments.AsNoTracking()
                .SingleOrDefaultAsync(item => item.TrackingCode == trackingCode, cancellationToken);
            if (shipment is null || !AuthIdentity.CanViewShipment(shipment, principal))
            {
                return Results.NotFound();
            }

            var history = await database.ShipmentHistory.AsNoTracking()
                .Where(item => item.TrackingCode == trackingCode)
                .Select(item => new ShipmentHistoryItem(
                    item.Id,
                    item.TrackingCode,
                    item.Status,
                    item.Location,
                    item.Description,
                    item.OccurredAt))
                .ToListAsync(cancellationToken);
            return Results.Ok(history
                .OrderBy(item => item.OccurredAt)
                .ThenBy(item => item.Id)
                .Select(item => item.Response));
        }).RequireAuthorization();
    }

    private sealed record ShipmentListItem(
        string TrackingCode,
        string SenderName,
        string RecipientName,
        string Origin,
        string Destination,
        string CurrentLocation,
        string Status,
        DateTimeOffset CreatedAt,
        DateTimeOffset UpdatedAt,
        string? SenderEmail,
        string? RecipientEmail);

    private sealed record ShipmentHistoryItem(
        long Id,
        string TrackingCode,
        string Status,
        string Location,
        string? Description,
        DateTimeOffset OccurredAt)
    {
        public ShipmentHistoryResponse Response => new(TrackingCode, Status, Location, Description, OccurredAt);
    }
}
