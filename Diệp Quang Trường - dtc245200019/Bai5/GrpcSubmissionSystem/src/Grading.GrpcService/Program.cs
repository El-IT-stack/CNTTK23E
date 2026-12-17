using Grading.GrpcService.Services;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddGrpc();
builder.Services.AddSingleton<GradeHistoryStore>();

var app = builder.Build();
app.MapGrpcService<GradingServiceImpl>();
app.MapGet("/", () => "Grading.GrpcService dang chay.");
app.Run();
