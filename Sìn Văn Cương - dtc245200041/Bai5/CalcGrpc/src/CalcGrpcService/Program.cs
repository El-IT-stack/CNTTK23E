using CalcGrpcService.Services;
using Microsoft.AspNetCore.Server.Kestrel.Core;
var builder = WebApplication.CreateBuilder(args);
builder.Services.AddGrpc();
// Ép Kestrel lắng nghe cổng 5200 bằng giao thức HTTP/2 (không TLS)
builder.WebHost.ConfigureKestrel(options =>
{
    options.ListenLocalhost(5200, o => o.Protocols = HttpProtocols.Http2);
});
var app = builder.Build();
app.MapGrpcService<CalculatorService>();
app.MapGet("/", () => "CalcGrpcService dang chay.");
app.Run();