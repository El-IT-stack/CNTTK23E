using Grading.GrpcService.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton<SubmissionHistoryStore>();
builder.Services.AddGrpc();

var app = builder.Build();

app.MapGrpcService<GradingServiceImpl>();
app.MapGet("/", () => "Grading.GrpcService dang chay.");

app.Run();
