using Microsoft.AspNetCore.Server.Kestrel.Core;
using MySqlConnector;
using Schedule.Grpc.Services;

var builder = WebApplication.CreateBuilder(args);

// Cấu hình dual-port: 5201 cho HTTP/2 gRPC nội bộ, 5211 cho HTTP/1.1 /health
var grpcPort = builder.Configuration.GetValue<int>("Ports:Grpc", 5201);
var healthPort = builder.Configuration.GetValue<int>("Ports:Health", 5211);

builder.WebHost.ConfigureKestrel(options =>
{
    options.ListenAnyIP(grpcPort, o => o.Protocols = HttpProtocols.Http2);
    options.ListenAnyIP(healthPort, o => o.Protocols = HttpProtocols.Http1);
});

builder.Services.AddGrpc();

var app = builder.Build();

app.MapGrpcService<ClinicScheduleServiceImpl>();

app.MapGet("/health", () => Results.Ok(new
{
    service = "Schedule.Grpc",
    status = "Healthy",
    grpcPort,
    timestamp = DateTimeOffset.UtcNow
}));

app.MapGet("/health/ready", async (IConfiguration config, CancellationToken ct) =>
{
    try
    {
        await using var conn = new MySqlConnection(config.GetConnectionString("DefaultConnection"));
        await conn.OpenAsync(ct);
        return Results.Ok(new { service = "Schedule.Grpc", status = "Ready", database = "Connected" });
    }
    catch (Exception ex)
    {
        return Results.Json(new { service = "Schedule.Grpc", status = "Unhealthy", error = ex.Message }, statusCode: 503);
    }
});

app.MapGet("/", () => Results.Ok("Schedule.Grpc đang chạy. Vui lòng kết nối bằng gRPC Client (HTTP/2)."));

app.Run();
