using Grading.GrpcService.Services;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton<GradingStore>();
builder.Services.AddGrpc();

var app = builder.Build();
app.MapGrpcService<GradingService>();
app.MapGet("/", () => "Grading.GrpcService dang chay (HTTP/2 gRPC).");
app.Run();
