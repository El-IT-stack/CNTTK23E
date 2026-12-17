using System.Text.Json;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

var assignments = new List<Assignment>
{
    new(1, "REST va GraphQL", "So sanh REST voi GraphQL trong he thong EduSubmit.", new DateOnly(2026, 5, 15), true, 10),
    new(2, "Thiet ke API", "Thuc hanh truy van du lieu bai tap va luot nop.", new DateOnly(2026, 5, 22), false, 20)
};

var submissions = new List<Submission>
{
    new("sub-001", 1, "SV001", new DateTimeOffset(2026, 4, 10, 9, 0, 0, TimeSpan.Zero), "graded"),
    new("sub-002", 1, "SV002", new DateTimeOffset(2026, 4, 11, 10, 30, 0, TimeSpan.Zero), "submitted"),
    new("sub-003", 2, "SV001", new DateTimeOffset(2026, 4, 12, 14, 15, 0, TimeSpan.Zero), "submitted")
};

var executor = new SimpleGraphqlExecutor(assignments, submissions);

app.MapGet("/", () => Results.Ok(new
{
    service = "EduSubmit GraphQL API",
    status = "running"
}));

app.MapGet("/api/assignments", () =>
    Results.Ok(assignments.Select(assignment => ToRestAssignment(assignment, submissions))));

app.MapGet("/api/assignments/{id:int}", (int id) =>
{
    var assignment = assignments.FirstOrDefault(item => item.Id == id);
    return assignment is null
        ? Results.NotFound(new { error = "Assignment not found." })
        : Results.Ok(ToRestAssignment(assignment, submissions));
});

app.MapPost("/graphql", async (HttpRequest request) =>
{
    JsonDocument document;
    try
    {
        document = await JsonDocument.ParseAsync(request.Body);
    }
    catch (JsonException)
    {
        return Results.BadRequest(new
        {
            errors = new[] { new { message = "Request body must be valid JSON." } }
        });
    }

    using (document)
    {
        if (document.RootElement.ValueKind != JsonValueKind.Object ||
            !document.RootElement.TryGetProperty("query", out var queryElement) ||
            queryElement.ValueKind != JsonValueKind.String ||
            string.IsNullOrWhiteSpace(queryElement.GetString()))
        {
            return Results.BadRequest(new
            {
                errors = new[] { new { message = "A non-empty string property named 'query' is required." } }
            });
        }

        try
        {
            return Results.Ok(new { data = executor.Execute(queryElement.GetString()!) });
        }
        catch (GraphqlRequestException exception)
        {
            return Results.BadRequest(new
            {
                errors = new[] { new { message = exception.Message } }
            });
        }
    }
});

app.Run();

static object ToRestAssignment(Assignment assignment, IReadOnlyList<Submission> submissions) => new
{
    assignment.Id,
    assignment.Title,
    assignment.Description,
    assignment.DueDate,
    assignment.IsOpen,
    assignment.MaxPoints,
    SubmissionCount = submissions.Count(item => item.AssignmentId == assignment.Id),
    Submissions = submissions.Where(item => item.AssignmentId == assignment.Id)
};

sealed record Assignment(
    int Id,
    string Title,
    string Description,
    DateOnly DueDate,
    bool IsOpen,
    int MaxPoints);

sealed record Submission(
    string Id,
    int AssignmentId,
    string StudentCode,
    DateTimeOffset SubmittedAt,
    string Status);
