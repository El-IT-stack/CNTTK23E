using Grading.Worker;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddHostedService<GradingService>();

await builder.Build().RunAsync();
