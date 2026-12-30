using RabbitMQ.Client;
using Server.Services;
using Microsoft.AspNetCore.Server.Kestrel.Core;
var builder = WebApplication.CreateBuilder(args);

builder.WebHost.ConfigureKestrel(options =>
{
    options.ListenLocalhost(5200, o => o.Protocols = HttpProtocols.Http2);
});

builder.Services.AddSingleton<IConnection>(_ =>
{
    var factory = new ConnectionFactory
    {
        HostName = "localhost",
        AutomaticRecoveryEnabled = true
    };
    return factory.CreateConnectionAsync().GetAwaiter().GetResult();
});

builder.Services.AddGrpc();

var app = builder.Build();

app.MapGrpcService<MaterialsServiceImpl>();
app.Services.GetRequiredService<IConnection>();
app.MapGet("/", () => "Workshop gRPC Service is running.");

app.Run();