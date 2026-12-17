using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton<SubmissionStore>();
builder.Services.AddSingleton<RabbitMqPublisher>();

var app = builder.Build();

app.MapGet("/", () => Results.Ok(new { service = "Submission.Api", status = "running" }));

app.MapPost("/api/submissions",
    async (SubmitAssignmentRequest request, SubmissionStore store, RabbitMqPublisher publisher, CancellationToken ct) =>
    {
        if (string.IsNullOrWhiteSpace(request.StudentId) ||
            string.IsNullOrWhiteSpace(request.AnswerText))
        {
            return Results.BadRequest(new { error = "studentId va answerText la bat buoc." });
        }
        if (request.Priority is < 1 or > 3)
        {
            return Results.BadRequest(new { error = "priority chi nhan 1 (thuong), 2 (cao), 3 (khan)." });
        }

        var submissionId = store.CreateProcessingSubmission();
        var job = new GradingJobMessage(
            submissionId,
            request.AssignmentId,
            request.StudentId,
            request.AnswerText,
            DateTimeOffset.UtcNow,
            request.Priority);

        await publisher.PublishAsync(job, ct);
        return Results.Accepted(
            $"/api/submissions/{submissionId}",
            new SubmissionAcceptedResponse(submissionId, "Processing", $"/api/submissions/{submissionId}"));
    });

app.MapGet("/api/submissions/{submissionId:int}",
    (int submissionId, SubmissionStore store) =>
        store.GetStatus(submissionId) is { } status
            ? Results.Ok(status)
            : Results.NotFound());

app.Run();

public sealed class SubmissionStore
{
    private readonly Dictionary<int, SubmissionStatusResponse> _statuses = [];
    private readonly object _sync = new();
    private int _nextSubmissionId = 1000;

    public int CreateProcessingSubmission()
    {
        lock (_sync)
        {
            var id = Interlocked.Increment(ref _nextSubmissionId);
            _statuses[id] = new SubmissionStatusResponse(id, "Processing");
            return id;
        }
    }

    public SubmissionStatusResponse? GetStatus(int submissionId)
    {
        lock (_sync)
        {
            return _statuses.TryGetValue(submissionId, out var status) ? status : null;
        }
    }

    public void SetGraded(int submissionId, int score, string gradedBy)
    {
        lock (_sync)
        {
            if (_statuses.ContainsKey(submissionId))
                _statuses[submissionId] = new SubmissionStatusResponse(submissionId, "Graded", score, gradedBy);
        }
    }
}

public sealed class RabbitMqPublisher(IConfiguration configuration)
{
    private readonly string _hostName = configuration["RabbitMQ:HostName"] ?? "localhost";
    private readonly string _userName = configuration["RabbitMQ:UserName"] ?? "guest";
    private readonly string _password = configuration["RabbitMQ:Password"] ?? "guest";

    public async Task PublishAsync(GradingJobMessage job, CancellationToken ct)
    {
        var factory = new ConnectionFactory
        {
            HostName = _hostName,
            UserName = _userName,
            Password = _password,
            AutomaticRecoveryEnabled = true,
            NetworkRecoveryInterval = TimeSpan.FromSeconds(10)
        };
        await using var connection = await factory.CreateConnectionAsync(ct);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);
        await channel.QueueDeclareAsync(
            MessagingNames.GradingQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: ct);

        var body = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(job));
        var properties = new BasicProperties
        {
            ContentType = "application/json",
            MessageId = job.SubmissionId.ToString(),
            Persistent = true
        };
        await channel.BasicPublishAsync(
            exchange: string.Empty,
            routingKey: MessagingNames.GradingQueue,
            mandatory: false,
            basicProperties: properties,
            body: body,
            cancellationToken: ct);
    }
}
