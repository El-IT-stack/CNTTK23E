using Grading.GrpcService.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddGrpc();
builder.Services.AddSingleton<SubmissionStore>();

var app = builder.Build();

app.MapGrpcService<GradingService>();
app.MapGet("/", () => "Grading.GrpcService dang chay.");

app.Run();