using System.Text;
using System.Text.Json;
using RabbitMQ.Client;
using RabbitMQ.Client.Exceptions;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();
const string queueName = "edusubmit.grading.queue";
var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);

app.MapGet("/health", () => Results.Ok(new { status = "healthy", service = "submission-api" }));
app.MapPost("/api/submissions", async (SubmitRequest request, IConfiguration configuration, ILoggerFactory loggerFactory, CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(request.StudentId) || string.IsNullOrWhiteSpace(request.AssignmentId))
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["StudentId/AssignmentId"] = ["StudentId and AssignmentId are required."] });

    var logger = loggerFactory.CreateLogger("SubmissionPublisher");
    try
    {
        var factory = new ConnectionFactory
        {
            HostName = configuration["RabbitMQ:HostName"] ?? "localhost",
            UserName = configuration["RabbitMQ:UserName"] ?? "guest",
            Password = configuration["RabbitMQ:Password"] ?? "guest"
        };
        await using var connection = await factory.CreateConnectionAsync("Submission.Api", cancellationToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);
        await channel.QueueDeclareAsync(queueName, durable: true, exclusive: false, autoDelete: false, cancellationToken: cancellationToken);

        var message = new GradingSubmission(Guid.NewGuid(), request.StudentId, request.AssignmentId, request.Question, request.AnswerText, request.ExpectedAnswer, request.ProcessingSeconds, DateTimeOffset.UtcNow);
        var body = JsonSerializer.SerializeToUtf8Bytes(message, jsonOptions);
        var properties = new BasicProperties { Persistent = true, MessageId = message.SubmissionId.ToString(), ContentType = "application/json" };
        await channel.BasicPublishAsync("", queueName, mandatory: true, basicProperties: properties, body: body, cancellationToken: cancellationToken);
        logger.LogInformation("Accepted submission {SubmissionId} for {StudentId}", message.SubmissionId, message.StudentId);
        return Results.Accepted($"/api/submissions/{message.SubmissionId}", new { message.SubmissionId, status = "queued" });
    }
    catch (BrokerUnreachableException exception)
    {
        logger.LogError(exception, "RabbitMQ is unavailable; submission was not queued.");
        return Results.Json(new { error = "BrokerUnreachableException", message = "RabbitMQ is unavailable; retry after the broker is restored." }, statusCode: StatusCodes.Status500InternalServerError);
    }
});
app.Run();

public sealed record SubmitRequest(string StudentId, string AssignmentId, string Question, string? AnswerText, string ExpectedAnswer, int ProcessingSeconds = 10);
public sealed record GradingSubmission(Guid SubmissionId, string StudentId, string AssignmentId, string Question, string? AnswerText, string ExpectedAnswer, int ProcessingSeconds, DateTimeOffset SubmittedAt);
