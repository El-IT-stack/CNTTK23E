using System.Text.Json;
using Submission.GraphqlApi;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

List<Assignment> assignments =
[
    new(1, "REST API", "Build a REST API for assignment management.",
        new DateOnly(2026, 12, 1), true,
        [new("dtc245200858", "Submitted"), new("dtc245200287", "Submitted")], 10),
    new(2, "GraphQL API", "Implement field selection with a lightweight executor.",
        new DateOnly(2026, 12, 8), true,
        [new("dtc245200858", "Draft")], 15),
    new(3, "API comparison report", "Compare REST and GraphQL response payloads.",
        new DateOnly(2026, 12, 15), false,
        [], 5)
];
var executor = new SimpleGraphqlExecutor(assignments);

app.MapGet("/", () => new
{
    service = "EduSubmitGraphqlApi",
    graphqlEndpoint = "/graphql",
    restEndpoint = "/api/assignments"
});

app.MapGet("/api/assignments", () => assignments);

app.MapPost("/graphql", async (HttpRequest request, CancellationToken cancellationToken) =>
{
    if (!request.HasJsonContentType())
    {
        return Results.Json(new { errors = new[] { "Content-Type must be application/json." } },
            statusCode: StatusCodes.Status415UnsupportedMediaType);
    }

    string query;
    try
    {
        using var document = await JsonDocument.ParseAsync(request.Body, cancellationToken: cancellationToken);
        query = document.RootElement.ValueKind == JsonValueKind.Object
            && document.RootElement.TryGetProperty("query", out var queryElement)
            && queryElement.ValueKind == JsonValueKind.String
                ? queryElement.GetString() ?? string.Empty
                : string.Empty;
    }
    catch (JsonException)
    {
        return Results.Json(new { errors = new[] { "Request body must be valid JSON." } },
            statusCode: StatusCodes.Status400BadRequest);
    }

    var result = executor.ExecuteQuery(query);
    return Results.Json(result.Body, statusCode: result.StatusCode);
});

app.Run();
