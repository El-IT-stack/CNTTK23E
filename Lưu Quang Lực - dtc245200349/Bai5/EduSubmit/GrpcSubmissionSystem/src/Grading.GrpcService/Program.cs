var builder=WebApplication.CreateBuilder(args);builder.Services.AddGrpc();builder.Services.AddSingleton<Grader>();var app=builder.Build();app.MapGrpcService<Grader>();app.Run();
