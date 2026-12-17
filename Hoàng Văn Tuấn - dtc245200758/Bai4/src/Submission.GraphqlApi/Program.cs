using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using Submission.GraphqlApi.Models;
using Submission.GraphqlApi.Services;
using SubmissionRecord = global::Submission.GraphqlApi.Models.Submission;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

var assignments = new[]
{
    new Assignment("A001", "REST API fundamentals", "Build CRUD endpoints for a task tracker.", new DateOnly(2026, 12, 15), true, 100),
    new Assignment("A002", "GraphQL query practice", "Create a small GraphQL query executor.", new DateOnly(2026, 12, 20), true, 100),
    new Assignment("A003", "Final project report", "Submit the final project report and reflection.", new DateOnly(2026, 11, 30), false, 50)
};

var submissions = new[]
{
    new SubmissionRecord("S001", "A001", "Student One", new DateTime(2026, 11, 24, 9, 0, 0, DateTimeKind.Utc)),
    new SubmissionRecord("S002", "A001", "Student Two", new DateTime(2026, 11, 24, 10, 30, 0, DateTimeKind.Utc)),
    new SubmissionRecord("S003", "A002", "Student One", new DateTime(2026, 11, 25, 8, 15, 0, DateTimeKind.Utc))
};

var executor = new SimpleGraphqlExecutor();

app.MapGet("/", () => Results.Ok(new
{
    service = "EduSubmit API",
    restEndpoint = "GET /api/assignments",
    graphqlEndpoint = "POST /graphql"
}));

app.MapGet("/api/assignments", () => Results.Json(assignments.Select(assignment =>
    new
    {
        assignment.Id,
        assignment.Title,
        assignment.Description,
        dueDate = assignment.DueDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        assignment.IsOpen,
        assignment.MaxPoints,
        submissionCount = submissions.Count(submission => submission.AssignmentId == assignment.Id)
    })));

app.MapPost("/graphql", async (HttpRequest request) =>
{
    if (!MediaTypeHeaderValue.TryParse(request.ContentType, out var contentType)
        || !string.Equals(contentType.MediaType, "application/json", StringComparison.OrdinalIgnoreCase))
    {
        return Results.Json(
            new { errors = new[] { "Content-Type must be application/json." } },
            statusCode: StatusCodes.Status415UnsupportedMediaType);
    }

    JsonDocument document;
    try
    {
        document = await JsonDocument.ParseAsync(request.Body);
    }
    catch (JsonException)
    {
        return Results.Json(
            new { errors = new[] { "Request body must be valid JSON." } },
            statusCode: StatusCodes.Status400BadRequest);
    }

    using (document)
    {
        if (document.RootElement.ValueKind != JsonValueKind.Object
            || !document.RootElement.TryGetProperty("query", out var queryElement)
            || queryElement.ValueKind != JsonValueKind.String
            || string.IsNullOrWhiteSpace(queryElement.GetString()))
        {
            return Results.Json(
                new { errors = new[] { "A non-empty string property named 'query' is required." } },
                statusCode: StatusCodes.Status400BadRequest);
        }

        var result = executor.Execute(queryElement.GetString()!, assignments, submissions);
        if (result.Errors is not null)
        {
            return Results.Json(new { errors = result.Errors }, statusCode: StatusCodes.Status400BadRequest);
        }

        return Results.Json(new { data = result.Data });
    }
});

app.Run();
