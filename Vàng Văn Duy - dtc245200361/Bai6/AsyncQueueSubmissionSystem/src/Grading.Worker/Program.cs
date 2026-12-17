using Grading.Worker;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddHostedService<GradingQueueWorker>();
await builder.Build().RunAsync();
