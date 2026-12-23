var builder=WebApplication.CreateBuilder(args);builder.Services.AddGrpc();builder.Services.AddSingleton<CalculatorService>();var app=builder.Build();app.MapGrpcService<CalculatorService>();app.Run();
