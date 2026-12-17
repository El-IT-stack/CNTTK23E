using TaskQueue.Worker;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddHostedService<QueueWorker>();
await builder.Build().RunAsync();
