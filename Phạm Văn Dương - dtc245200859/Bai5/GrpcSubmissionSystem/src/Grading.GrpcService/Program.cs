using Grading.GrpcService.Services;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddGrpc();
builder.Services.AddSingleton<GradeStore>();

var app = builder.Build();

app.MapGrpcService<GradingService>();
app.MapGet("/", () => "Grading.GrpcService dang chay. HTTP/2 + gRPC.");

app.Run();
