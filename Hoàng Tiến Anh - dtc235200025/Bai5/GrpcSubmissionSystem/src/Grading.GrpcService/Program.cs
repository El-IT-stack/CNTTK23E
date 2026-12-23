using Grading.Services;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddGrpc();
builder.Services.AddSingleton<GradeStore>();
var app = builder.Build();
app.MapGrpcService<SubmissionGradingService>();
app.Run();
