using System.Text;
using Booking.Contracts.Messaging;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using MySqlConnector;
using Notification.Api.Hubs;
using Notification.Api.Workers;

var builder = WebApplication.CreateBuilder(args);

var port = builder.Configuration.GetValue<int>("Ports:Http", 5202);
builder.WebHost.UseUrls($"http://+:{port}");

builder.Services.Configure<RabbitMqOptions>(builder.Configuration.GetSection(RabbitMqOptions.SectionName));
builder.Services.AddSingleton<NotificationRuntimeState>();

// JWT xác thực cho SignalR (truyền qua query string ?access_token=...)
var jwtSecret = builder.Configuration["Jwt:Secret"] ?? "AnTamCare_Dev_Jwt_Secret_Key_At_Least_32_Chars_2026!";
var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecret));

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = false,
            ValidateAudience = false,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = key
        };
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"];
                var path = context.HttpContext.Request.Path;
                if (!string.IsNullOrEmpty(accessToken) && path.StartsWithSegments("/hubs"))
                    context.Token = accessToken;
                return Task.CompletedTask;
            }
        };
    });

builder.Services.AddAuthorization();
builder.Services.AddSignalR();
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
        policy.SetIsOriginAllowed(_ => true)
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials());
});

builder.Services.AddHostedService<QueueEventSubscriber>();

var app = builder.Build();

app.UseCors();
app.UseAuthentication();
app.UseAuthorization();

app.MapHub<QueueHub>("/hubs/queue");

app.MapGet("/health", (NotificationRuntimeState s) => Results.Ok(new
{
    service = "Notification.Api",
    status = "Healthy",
    rabbitMqConnected = s.RabbitMqConnected,
    eventsDelivered = s.EventsDelivered,
    lastEventAt = s.LastEventAt
}));

app.MapGet("/health/ready", async (IConfiguration config, NotificationRuntimeState s, CancellationToken ct) =>
{
    try
    {
        await using var conn = new MySqlConnection(config.GetConnectionString("DefaultConnection"));
        await conn.OpenAsync(ct);
        var ready = s.RabbitMqConnected;
        return Results.Json(
            new
            {
                service = "Notification.Api",
                status = ready ? "Ready" : "Degraded",
                database = "Connected",
                rabbitMq = ready ? "Connected" : "Disconnected",
                lastError = s.LastError
            },
            statusCode: ready ? 200 : 503);
    }
    catch (Exception ex)
    {
        return Results.Json(new { service = "Notification.Api", status = "Unhealthy", error = ex.Message }, statusCode: 503);
    }
});

app.MapGet("/", () => Results.Ok(new
{
    service = "Notification.Api",
    hub = "/hubs/queue",
    status = "running"
}));

app.Run();
