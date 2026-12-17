using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

// Minimal SDL schema:
// type Book { id: ID!, title: String!, author: String!, year: Int, genre: String }
// type Query { books: [Book!]! }
var books = new List<Book>
{
    new(1, "C# in Depth", "Jon Skeet", 2019, "Programming"),
    new(2, "Designing Data-Intensive Applications", "Martin Kleppmann", 2017, "Distributed Systems"),
    new(3, "Clean Architecture", "Robert C. Martin", 2017, "Software Engineering"),
    new(4, "The Pragmatic Programmer", "Andrew Hunt, David Thomas", 2019, "Software Engineering"),
    new(5, "Building Microservices", "Sam Newman", 2021, "Distributed Systems")
};

app.MapGet("/", () => Results.Ok(new
{
    service = "BookGraphqlApi",
    graphqlEndpoint = "/graphql"
}));

app.MapPost("/graphql", (GraphqlRequest request) =>
{
    var response = ExecuteQuery(request.Query, books);
    return response.HasErrors
        ? Results.BadRequest(response)
        : Results.Ok(response);
});

app.Run();

static List<string> ParseBookFields(string query)
{
    var normalized = Regex.Replace(query, @"\s+", " ");
    var match = Regex.Match(
        normalized,
        @"books\s*\{\s*(?<fields>[A-Za-z\s]+?)\s*\}",
        RegexOptions.IgnoreCase);

    if (!match.Success)
    {
        return [];
    }

    return match.Groups["fields"].Value
        .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Distinct(StringComparer.Ordinal)
        .ToList();
}

static GraphqlResponse ExecuteQuery(string? query, List<Book> books)
{
    if (string.IsNullOrWhiteSpace(query))
    {
        return GraphqlResponse.FromErrors("Truy van GraphQL khong duoc rong.");
    }

    var requestedFields = ParseBookFields(query);
    if (requestedFields.Count == 0)
    {
        return GraphqlResponse.FromErrors("Truy van can co dang: query { books { id title } }.");
    }

    var unsupportedFields = requestedFields
        .Where(field => !BookSchema.SupportedFields.Contains(field))
        .ToList();

    if (unsupportedFields.Count > 0)
    {
        return GraphqlResponse.FromErrors(
            $"Truong khong ho tro: {string.Join(", ", unsupportedFields)}. Cac truong ho tro: id, title, author, year, genre");
    }

    var shaped = books
        .Select(book => ShapeBook(book, requestedFields))
        .ToList();

    return GraphqlResponse.FromData(new() { ["books"] = shaped });
}

static Dictionary<string, object?> ShapeBook(Book book, List<string> fields)
{
    var result = new Dictionary<string, object?>(fields.Count, StringComparer.Ordinal);

    foreach (var field in fields)
    {
        result[field] = field switch
        {
            "id" => book.Id,
            "title" => book.Title,
            "author" => book.Author,
            "year" => book.Year,
            "genre" => book.Genre,
            _ => throw new InvalidOperationException($"Unsupported field: {field}")
        };
    }

    return result;
}

static class BookSchema
{
    public static readonly HashSet<string> SupportedFields = new(StringComparer.Ordinal)
    {
        "id",
        "title",
        "author",
        "year",
        "genre"
    };
}

record Book(int Id, string Title, string Author, int Year, string Genre);

record GraphqlRequest(string? Query);

sealed record GraphqlResponse(Dictionary<string, object?>? Data, string[]? Errors)
{
    [JsonIgnore]
    public bool HasErrors => Errors is { Length: > 0 };

    public static GraphqlResponse FromData(Dictionary<string, object?> data) =>
        new(data, null);

    public static GraphqlResponse FromErrors(params string[] errors) =>
        new(null, errors);
}
