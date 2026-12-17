using Grading.GrpcService.Services;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddGrpc();
builder.Services.AddSingleton(new StudentEventStore<EduSubmit.Grpc.GradeRecord>(record => record.StudentId));
builder.Services.AddSingleton(new StudentEventStore<EduSubmit.Grpc.Notification>(notification => notification.StudentId));

var app = builder.Build();
app.MapGrpcService<GradingService>();
app.MapGrpcService<NotificationService>();
app.MapGet("/", () => "EduSubmit grading gRPC services are running.");
app.Run();
