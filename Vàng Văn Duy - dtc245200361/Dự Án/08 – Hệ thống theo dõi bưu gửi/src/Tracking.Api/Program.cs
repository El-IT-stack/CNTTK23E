using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Tracking.Api.Api;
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
builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "Tracking.Auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;
        options.Events.OnValidatePrincipal = async context =>
        {
            var principal = context.Principal;
            var userId = principal is null ? null : AuthIdentity.GetUserId(principal);
            var role = principal?.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value;
            var database = context.HttpContext.RequestServices.GetRequiredService<TrackingDbContext>();
            var accountIsActive = userId is not null && role is not null
                && await database.UserAccounts.AsNoTracking().AnyAsync(
                    user => user.Id == userId && user.IsActive && user.Role == role);
            if (!accountIsActive)
            {
                context.RejectPrincipal();
                await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            }
        };
        options.Events.OnRedirectToLogin = context =>
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        };
        options.Events.OnRedirectToAccessDenied = context =>
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        };
    });
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("AdminOnly", policy => policy.RequireRole(UserRoles.Admin));
    options.AddPolicy("ManagerOrAdmin", policy => policy.RequireRole(UserRoles.Manager, UserRoles.Admin));
});

var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
{
    var database = scope.ServiceProvider.GetRequiredService<TrackingDbContext>();
    await database.Database.EnsureCreatedAsync();
    await EnsureAccountSchemaAsync(database);
}

app.UseDefaultFiles();
app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.Use(async (context, next) =>
{
    var isWriteRequest = HttpMethods.IsPost(context.Request.Method)
        || HttpMethods.IsPut(context.Request.Method)
        || HttpMethods.IsPatch(context.Request.Method)
        || HttpMethods.IsDelete(context.Request.Method);
    var requiresAuthorization = (context.GetEndpoint()?.Metadata.GetOrderedMetadata<IAuthorizeData>().Count ?? 0) > 0;
    if (isWriteRequest && requiresAuthorization)
    {
        var expected = context.User.FindFirst(AuthIdentity.CsrfClaim)?.Value;
        var supplied = context.Request.Headers["X-CSRF-Token"].ToString();
        var expectedBytes = Encoding.UTF8.GetBytes(expected ?? string.Empty);
        var suppliedBytes = Encoding.UTF8.GetBytes(supplied);
        if (expectedBytes.Length == 0
            || expectedBytes.Length != suppliedBytes.Length
            || !CryptographicOperations.FixedTimeEquals(expectedBytes, suppliedBytes))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsJsonAsync(new { message = "Yêu cầu không hợp lệ." });
            return;
        }
    }

    await next();
});
app.UseAuthorization();

app.MapGet("/", () => Results.Ok(new { service = "Tracking.Api", status = "running" }));
app.MapGet("/health", () => Results.Ok(new { status = "healthy" }));
app.MapAccountEndpoints();
app.MapManagementEndpoints();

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

    ShipmentOperations.AddHistoryAndOutbox(
        database,
        shipment,
        ShipmentStatuses.Created,
        shipment.CurrentLocation,
        "Shipment created.",
        now);
    database.Shipments.Add(shipment);
    await database.SaveChangesAsync(cancellationToken);

    return Results.CreatedAtRoute(
        "GetShipment",
        new { trackingCode },
        ToResponse(shipment));
}).RequireAuthorization("ManagerOrAdmin");

app.MapGet("/shipments/{trackingCode}", async (
    string trackingCode,
    System.Security.Claims.ClaimsPrincipal principal,
    TrackingDbContext database,
    CancellationToken cancellationToken) =>
{
    var shipment = await database.Shipments
        .AsNoTracking()
        .SingleOrDefaultAsync(item => item.TrackingCode == trackingCode, cancellationToken);

    return shipment is null || !AuthIdentity.CanViewShipment(shipment, principal)
        ? Results.NotFound()
        : Results.Ok(ToResponse(shipment));
}).WithName("GetShipment").RequireAuthorization();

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

    ShipmentOperations.AddHistoryAndOutbox(
        database,
        shipment,
        request.Status,
        location,
        request.Description?.Trim(),
        occurredAt);
    await database.SaveChangesAsync(cancellationToken);

    return Results.Created(
        $"/shipments/{trackingCode}/history",
        new ShipmentHistoryResponse(trackingCode, request.Status, location, request.Description?.Trim(), occurredAt));
}).RequireAuthorization("ManagerOrAdmin");

app.MapGet("/shipments/{trackingCode}/history", async (
    string trackingCode,
    System.Security.Claims.ClaimsPrincipal principal,
    TrackingDbContext database,
    CancellationToken cancellationToken) =>
{
    var shipment = await database.Shipments.AsNoTracking()
        .SingleOrDefaultAsync(item => item.TrackingCode == trackingCode, cancellationToken);
    if (shipment is null || !AuthIdentity.CanViewShipment(shipment, principal))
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
}).RequireAuthorization();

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

static async Task EnsureAccountSchemaAsync(TrackingDbContext database)
{
    await database.Database.ExecuteSqlRawAsync("""
        CREATE TABLE IF NOT EXISTS "UserAccounts" (
            "Id" INTEGER NOT NULL CONSTRAINT "PK_UserAccounts" PRIMARY KEY AUTOINCREMENT,
            "Email" TEXT NOT NULL,
            "DisplayName" TEXT NOT NULL,
            "Role" TEXT NOT NULL,
            "PasswordHash" TEXT NOT NULL,
            "IsActive" INTEGER NOT NULL,
            "CreatedAt" TEXT NOT NULL
        );
        CREATE UNIQUE INDEX IF NOT EXISTS "IX_UserAccounts_Email" ON "UserAccounts" ("Email");
        """);

    var shipmentColumns = await database.Database
        .SqlQueryRaw<string>("SELECT \"name\" AS \"Value\" FROM pragma_table_info('Shipments')")
        .ToListAsync();
    if (!shipmentColumns.Contains("SenderUserId", StringComparer.Ordinal))
    {
        await database.Database.ExecuteSqlRawAsync("ALTER TABLE \"Shipments\" ADD COLUMN \"SenderUserId\" INTEGER NULL");
    }
    if (!shipmentColumns.Contains("RecipientUserId", StringComparer.Ordinal))
    {
        await database.Database.ExecuteSqlRawAsync("ALTER TABLE \"Shipments\" ADD COLUMN \"RecipientUserId\" INTEGER NULL");
    }
}

sealed record CreateShipmentRequest(string SenderName, string RecipientName, string Origin, string Destination);
