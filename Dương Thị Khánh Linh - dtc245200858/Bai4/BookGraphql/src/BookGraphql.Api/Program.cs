using System.Text.Json;
using BookGraphql.Api;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

Book[] books =
[
    new(1, "The Hobbit", "J.R.R. Tolkien", 1937, "Fantasy"),
    new(2, "Pride and Prejudice", "Jane Austen", 1813, "Classic"),
    new(3, "Dune", "Frank Herbert", 1965, "Science Fiction"),
    new(4, "The Little Prince", "Antoine de Saint-Exupery", 1943, "Fable"),
    new(5, "Norwegian Wood", "Haruki Murakami", 1987, "Fiction")
];
var executor = new BookGraphqlExecutor(books);

app.MapGet("/", () => new { service = "BookGraphqlApi", graphqlEndpoint = "/graphql" });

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
