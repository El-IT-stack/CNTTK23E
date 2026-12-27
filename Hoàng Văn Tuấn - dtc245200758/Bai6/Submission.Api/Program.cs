using System.Text.Json.Serialization;
using Submission.Api.Endpoints;
using Submission.Api.Services;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

builder.Services.AddSingleton<SubmissionStore>();
builder.Services.AddSingleton<ISubmissionService, SubmissionService>();
builder.Services.AddSingleton<SubmissionPublisher>();
builder.Services.AddHostedService<GradingResultConsumer>();

var app = builder.Build();
app.UseExceptionHandler();
app.UseStatusCodePages();
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapGet("/", () => TypedResults.Ok(new
{
    service = "EduSubmit asynchronous submission API",
    submit = "POST /api/submissions",
    status = "GET /api/submissions/{submissionId:guid}"
}));
app.MapSubmissionEndpoints();
app.Run();

public partial class Program;
