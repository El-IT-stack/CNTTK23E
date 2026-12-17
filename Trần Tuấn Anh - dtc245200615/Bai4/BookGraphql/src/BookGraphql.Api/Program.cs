using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

var builder = WebApplication.CreateBuilder(args);
var books = new List<Book>
{
    new(1, "C# in Depth", "Jon Skeet", 2019, "Programming"),
    new(2, "Designing Data-Intensive Applications", "Martin Kleppmann", 2017, "Architecture"),
    new(3, "Clean Code", "Robert C. Martin", 2008, "Programming"),
    new(4, "The Pragmatic Programmer", "Andrew Hunt", 2019, "Software Engineering"),
    new(5, "ASP.NET Core in Action", "Andrew Lock", 2023, "Web")
};

var app = builder.Build();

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

static GraphqlResponse ExecuteQuery(string? query, IReadOnlyList<Book> books)
{
    if (string.IsNullOrWhiteSpace(query))
    {
        return GraphqlResponse.FromError("Truy van GraphQL khong duoc rong.");
    }

    var requestedFields = ParseBookFields(query);
    if (requestedFields.Count == 0)
    {
        return GraphqlResponse.FromError(
            "Truy van can co dang: query { books { id title } }.");
    }

    string[] supportedFields = ["id", "title", "author", "year", "genre"];
    var unsupported = requestedFields
        .Where(field => !supportedFields.Contains(field, StringComparer.Ordinal))
        .ToArray();
    if (unsupported.Length > 0)
    {
        return GraphqlResponse.FromError(
            $"Truong khong ho tro: {string.Join(", ", unsupported)}. " +
            $"Cac truong ho tro: {string.Join(", ", supportedFields)}.");
    }

    var shapedBooks = books
        .Select(book => ShapeBook(book, requestedFields))
        .ToArray();
    return GraphqlResponse.FromData(new Dictionary<string, object?>
    {
        ["books"] = shapedBooks
    });
}

static List<string> ParseBookFields(string query)
{
    var normalized = Regex.Replace(query, @"\s+", " ");
    var match = Regex.Match(
        normalized,
        @"books\s*\{\s*(?<fields>[A-Za-z0-9_\s]+?)\s*\}",
        RegexOptions.CultureInvariant);
    if (!match.Success)
    {
        return [];
    }

    return match.Groups["fields"].Value
        .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Distinct(StringComparer.Ordinal)
        .ToList();
}

static Dictionary<string, object?> ShapeBook(Book book, IReadOnlyList<string> fields)
{
    var shaped = new Dictionary<string, object?>(StringComparer.Ordinal);
    foreach (var field in fields)
    {
        shaped[field] = field switch
        {
            "id" => book.Id,
            "title" => book.Title,
            "author" => book.Author,
            "year" => book.Year,
            "genre" => book.Genre,
            _ => null
        };
    }

    return shaped;
}

record Book(int Id, string Title, string Author, int Year, string Genre);
record GraphqlRequest(string? Query);

sealed record GraphqlResponse(
    Dictionary<string, object?>? Data,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string[]? Errors)
{
    [JsonIgnore]
    public bool HasErrors => Errors is { Length: > 0 };

    public static GraphqlResponse FromData(Dictionary<string, object?> data) =>
        new(data, null);

    public static GraphqlResponse FromError(string message) =>
        new(null, [message]);
}
