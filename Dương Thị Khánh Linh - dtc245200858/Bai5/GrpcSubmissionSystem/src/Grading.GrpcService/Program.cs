using Grading.GrpcService.Services;

var builder = WebApplication.CreateBuilder(args);

// Dang ky dich vu gRPC
builder.Services.AddGrpc();

var app = builder.Build();

// Cau hinh endpoint gRPC
app.MapGrpcService<GradingService>();

app.MapGet("/", () => "Grading gRPC Service is running!");

app.Run();