using System.Text.Json;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls(Environment.GetEnvironmentVariable("ASPNETCORE_URLS") ?? "http://localhost:5000");
builder.Logging.ClearProviders();
builder.Logging.AddConsole();

var assignments = new List<Assignment>
{
    new(1, "Bai tap REST API", "Xay dung API quan ly bai tap va luot nop.", new DateOnly(2026, 3, 15), true, 10,
        [new Submission("SV001", "received"), new Submission("SV002", "graded")]),
    new(2, "Bai tap SignalR", "Cap nhat trang thai theo thoi gian thuc.", new DateOnly(2026, 4, 10), true, 15,
        [new Submission("SV001", "processing")]),
    new(3, "Bai tap GraphQL", "Truy van dung cac truong can thiet.", new DateOnly(2026, 5, 1), false, 20,
        [])
};

var executor = new SimpleGraphqlExecutor(assignments);
var app = builder.Build();

app.MapGet("/", () => Results.Ok(new
{
    service = "EduSubmit GraphQL API",
    graphql = "POST /graphql",
    rest = "GET /api/assignments",
    sample = "query { assignments { id title isOpen } }"
}));

// REST endpoint kept for a fair response-size comparison in the client.
app.MapGet("/api/assignments", () => Results.Ok(assignments));

app.MapPost("/graphql", async (HttpContext context) =>
{
    if (!context.Request.HasJsonContentType()) return Results.StatusCode(StatusCodes.Status415UnsupportedMediaType);
    GraphqlRequest? request;
    try
    {
        request = await JsonSerializer.DeserializeAsync<GraphqlRequest>(context.Request.Body,
            new JsonSerializerOptions(JsonSerializerDefaults.Web), context.RequestAborted);
    }
    catch (JsonException)
    {
        return Results.BadRequest(GraphqlResponse.Fail("Than request phai la JSON hop le."));
    }
    var response = executor.Execute(request?.Query, request?.Variables);
    return response.Errors is { Count: > 0 }
        ? Results.BadRequest(response)
        : Results.Ok(response);
});

app.Run();

public sealed record Assignment(int Id, string Title, string Description, DateOnly DueDate,
    bool IsOpen, int MaxPoints, List<Submission> Submissions);
public sealed record Submission(string StudentCode, string Status);
public sealed record GraphqlRequest(string? Query, Dictionary<string, JsonElement>? Variables = null);
