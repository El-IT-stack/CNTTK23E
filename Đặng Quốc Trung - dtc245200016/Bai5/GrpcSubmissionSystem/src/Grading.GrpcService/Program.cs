using Grading.GrpcService.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Logging.ClearProviders();
builder.Logging.AddConsole();
builder.Services.AddGrpc();
builder.Services.AddSingleton<SubmissionHistoryStore>();

var app = builder.Build();

app.MapGrpcService<GradingService>();
app.MapGet("/", () => "Grading.GrpcService dang chay.");

app.Run();
