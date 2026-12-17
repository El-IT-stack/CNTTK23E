using CalcGrpcService.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddGrpc();

builder.WebHost.ConfigureKestrel(options =>
{
    options.ListenLocalhost(5240,
        listenOptions =>
        {
            listenOptions.Protocols =
                Microsoft.AspNetCore.Server.Kestrel.Core.HttpProtocols.Http2;
        });
});

var app = builder.Build();

app.MapGrpcService<CalculatorService>();

app.MapGet("/", () => "CalcGrpcService dang chay.");

app.Run();
