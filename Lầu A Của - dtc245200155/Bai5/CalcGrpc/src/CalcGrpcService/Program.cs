
var builder = WebApplication.CreateBuilder(args);

// Đăng ký dịch vụ gRPC
builder.Services.AddGrpc();

var app = builder.Build();

// Ánh xạ gRPC Service
app.MapGrpcService<CalculatorService>();

app.MapGet("/", () =>
    "Calculator gRPC Server is running.");

app.Run();

