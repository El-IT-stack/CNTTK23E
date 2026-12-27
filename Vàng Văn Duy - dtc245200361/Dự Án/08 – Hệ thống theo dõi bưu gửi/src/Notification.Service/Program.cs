using Notification.Service.Hubs;
using Notification.Service.Services;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSignalR();
builder.Services.AddHostedService<RabbitMqNotificationService>();

var app = builder.Build();
app.MapGet("/", () => Results.Ok(new { service = "Notification.Service", status = "running" }));
app.MapGet("/health", () => Results.Ok(new { status = "healthy" }));
app.MapHub<ShipmentNotificationsHub>("/hubs/notifications");
app.Run();
