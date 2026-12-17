using Grading.GrpcService.Services;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddGrpc();
builder.Services.AddSingleton<GradeHistoryStore>();

var app = builder.Build();
app.MapGrpcService<Grading.GrpcService.Services.GradingService>();
app.MapGet("/", () => "Grading.GrpcService dang chay (HTTP/2 only).");

app.Run();
