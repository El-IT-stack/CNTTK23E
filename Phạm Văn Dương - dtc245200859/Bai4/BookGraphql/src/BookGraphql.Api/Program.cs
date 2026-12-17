using System.Text.Json;
using System.Text.Json.Serialization;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls("http://localhost:5200");

var app = builder.Build();
var store = new BookStore();
var executor = new SimpleGraphqlExecutor(store);

app.MapGet("/", () => Results.Ok(new { service = "BookGraphql", endpoint = "/graphql", status = "ready" }));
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

public sealed class BookStore
{
    public List<Book> Books { get; } =
    [
        new("1", "Clean Code", "Robert C. Martin", 2008, "Software"),
        new("2", "Designing Data-Intensive Applications", "Martin Kleppmann", 2017, "Web"),
        new("3", "The Pragmatic Programmer", "Andrew Hunt", 1999, "Software")
    ];
}

public sealed record Book(string Id, string Title, string Author, int Year, string Genre);
