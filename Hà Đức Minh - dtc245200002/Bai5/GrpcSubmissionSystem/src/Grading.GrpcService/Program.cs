
using Grading.GrpcService.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddGrpc();

// Đăng ký kho lưu lịch sử chấm bài
builder.Services.AddSingleton<GradingStore>();

var app = builder.Build();

app.MapGrpcService<GradingService>();

app.Run();
