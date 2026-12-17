using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tracking.Api.Contracts;
using Tracking.Api.Data;
using Tracking.Api.Models;
using Tracking.Api.Services;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("Tracking")
    ?? "Data Source=tracking.db";
builder.Services.AddDbContext<TrackingDbContext>(options => options.UseSqlite(connectionString));
builder.Services.AddHostedService<OutboxPublisherService>();
builder.Services.AddSingleton(TimeProvider.System);

var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
{
    var database = scope.ServiceProvider.GetRequiredService<TrackingDbContext>();
    await database.Database.EnsureCreatedAsync();
}

app.MapGet("/", () => Results.Ok(new { service = "Tracking.Api", status = "running" }));
app.MapGet("/health", () => Results.Ok(new { status = "healthy" }));

app.MapPost("/shipments", async (
    CreateShipmentRequest request,
    TrackingDbContext database,
    TimeProvider timeProvider,
    CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(request.SenderName)
        || string.IsNullOrWhiteSpace(request.RecipientName)
        || string.IsNullOrWhiteSpace(request.Origin)
        || string.IsNullOrWhiteSpace(request.Destination))
    {
        return Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["shipment"] = ["SenderName, RecipientName, Origin, and Destination are required."]
        });
    }

    var now = timeProvider.GetUtcNow();
    var trackingCode = $"PKG-{Guid.NewGuid():N}"[..16].ToUpperInvariant();
    var shipment = new Shipment
    {
        TrackingCode = trackingCode,
        SenderName = request.SenderName.Trim(),
        RecipientName = request.RecipientName.Trim(),
        Origin = request.Origin.Trim(),
        Destination = request.Destination.Trim(),
        CurrentLocation = request.Origin.Trim(),
        Status = ShipmentStatuses.Created,
        CreatedAt = now,
        UpdatedAt = now
    };

    AddHistoryAndOutbox(database, shipment, ShipmentStatuses.Created, shipment.CurrentLocation, "Shipment created.", now);
    database.Shipments.Add(shipment);
    await database.SaveChangesAsync(cancellationToken);

    return Results.CreatedAtRoute(
        "GetShipment",
        new { trackingCode },
        ToResponse(shipment));
});

app.MapGet("/shipments/{trackingCode}", async (
    string trackingCode,
    TrackingDbContext database,
    CancellationToken cancellationToken) =>
{
    var shipment = await database.Shipments
        .AsNoTracking()
        .SingleOrDefaultAsync(item => item.TrackingCode == trackingCode, cancellationToken);

    return shipment is null ? Results.NotFound() : Results.Ok(ToResponse(shipment));
}).WithName("GetShipment");

app.MapPost("/shipments/{trackingCode}/events", async (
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
            ["event"] = ["Status must be Created, InTransit, AtHub, Delivered, or Failed, and Location is required."]
        });
    }

    var shipment = await database.Shipments
        .Include(item => item.History)
        .SingleOrDefaultAsync(item => item.TrackingCode == trackingCode, cancellationToken);

    if (shipment is null)
    {
        return Results.NotFound();
    }

    if (shipment.Status == ShipmentStatuses.Delivered)
    {
        return Results.Conflict(new { message = "A delivered shipment cannot be updated." });
    }

    var occurredAt = request.OccurredAt?.ToUniversalTime() ?? timeProvider.GetUtcNow();
    var location = request.Location.Trim();
    shipment.Status = request.Status;
    shipment.CurrentLocation = location;
    shipment.UpdatedAt = occurredAt;

    AddHistoryAndOutbox(database, shipment, request.Status, location, request.Description?.Trim(), occurredAt);
    await database.SaveChangesAsync(cancellationToken);

    return Results.Created(
        $"/shipments/{trackingCode}/history",
        new ShipmentHistoryResponse(trackingCode, request.Status, location, request.Description?.Trim(), occurredAt));
});

app.MapGet("/shipments/{trackingCode}/history", async (
    string trackingCode,
    TrackingDbContext database,
    CancellationToken cancellationToken) =>
{
    var shipmentExists = await database.Shipments
        .AnyAsync(item => item.TrackingCode == trackingCode, cancellationToken);
    if (!shipmentExists)
    {
        return Results.NotFound();
    }

    // SQLite cannot sort DateTimeOffset values, so order this shipment's history after materialization.
    var history = await database.ShipmentHistory
        .AsNoTracking()
        .Where(item => item.TrackingCode == trackingCode)
        .Select(item => new
        {
            item.Id,
            Response = new ShipmentHistoryResponse(
                item.TrackingCode,
                item.Status,
                item.Location,
                item.Description,
                item.OccurredAt)
        })
        .ToListAsync(cancellationToken);

    return Results.Ok(history
        .OrderBy(item => item.Response.OccurredAt)
        .ThenBy(item => item.Id)
        .Select(item => item.Response));
});

app.Run();

static ShipmentResponse ToResponse(Shipment shipment) => new(
    shipment.TrackingCode,
    shipment.SenderName,
    shipment.RecipientName,
    shipment.Origin,
    shipment.Destination,
    shipment.CurrentLocation,
    shipment.Status,
    shipment.CreatedAt,
    shipment.UpdatedAt);

static void AddHistoryAndOutbox(
    TrackingDbContext database,
    Shipment shipment,
    string status,
    string location,
    string? description,
    DateTimeOffset occurredAt)
{
    var history = new ShipmentHistory
    {
        TrackingCode = shipment.TrackingCode,
        Status = status,
        Location = location,
        Description = description,
        OccurredAt = occurredAt,
        Shipment = shipment
    };
    shipment.History.Add(history);

    var message = new ShipmentEventMessage(
        shipment.TrackingCode,
        shipment.SenderName,
        shipment.RecipientName,
        status,
        location,
        description,
        occurredAt);
    database.OutboxMessages.Add(new OutboxMessage
    {
        Payload = JsonSerializer.Serialize(message),
        CreatedAt = occurredAt
    });
}

sealed record CreateShipmentRequest(string SenderName, string RecipientName, string Origin, string Destination);

sealed record AddShipmentEventRequest(
    string Status,
    string Location,
    string? Description,
    DateTimeOffset? OccurredAt);

static class ShipmentStatuses
{
    public const string Created = "Created";
    public const string InTransit = "InTransit";
    public const string AtHub = "AtHub";
    public const string Delivered = "Delivered";
    public const string Failed = "Failed";

    public static readonly string[] All = [Created, InTransit, AtHub, Delivered, Failed];
}
