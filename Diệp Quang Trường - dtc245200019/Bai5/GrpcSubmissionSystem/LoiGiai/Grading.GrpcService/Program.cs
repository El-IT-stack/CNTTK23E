using Grading.GrpcService.Services;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddGrpc();
builder.Services.AddSingleton<GradeHistoryStore>();

var app = builder.Build();
app.MapGrpcService<GradingServiceImpl>();
app.MapGet("/", () => "Grading.GrpcService (LoiGiai BT1+BT2+BT3) dang chay.");
app.Run();
