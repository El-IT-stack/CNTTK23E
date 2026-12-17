using System.Text.Json;
using System.Text.Json.Serialization;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls("http://localhost:5000");

var app = builder.Build();
var store = EduStore.Create();
var executor = new SimpleGraphqlExecutor(store);

app.MapGet("/", () => Results.Ok(new { service = "EduSubmit", endpoint = "/graphql", status = "ready" }));
app.MapPost("/graphql", (GraphqlRequest request) =>
{
    var response = executor.Execute(request.Query, request.Variables);
    return response.Errors is { Count: > 0 }
        ? Results.Json(response, statusCode: StatusCodes.Status400BadRequest)
        : Results.Json(response, statusCode: StatusCodes.Status200OK);
});

app.Run();

public sealed record GraphqlRequest(
    [property: JsonPropertyName("query")] string? Query,
    [property: JsonPropertyName("variables")] Dictionary<string, JsonElement>? Variables);

public sealed class EduStore
{
    public List<Assignment> Assignments { get; } =
    [
        new(1, "Bai tap REST API", "Xay dung API quan ly bai tap va luot nop.", "2026-03-15", true,
            [new("SV001", "received"), new("SV002", "graded")]),
        new(2, "Bai tap SignalR", "Theo doi trang thai bai nop theo thoi gian thuc.", "2026-03-22", true,
            [new("SV001", "processing")]),
        new(3, "Bai tap GraphQL", "Truy van du lieu theo dung nhu cau cua man hinh.", "2026-03-29", false, [])
    ];

    public static EduStore Create() => new();
}

public sealed record Assignment(int Id, string Title, string Description, string DueDate, bool IsOpen, List<Submission> Submissions);
public sealed record Submission(string StudentCode, string Status);
