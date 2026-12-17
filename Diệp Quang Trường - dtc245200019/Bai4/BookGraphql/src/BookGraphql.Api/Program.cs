using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

var books = new List<Book>
{
    new(1, "C# in Depth", "Jon Skeet", 2019, "Programming"),
    new(2, "Designing Data-Intensive Applications", "Martin Kleppmann", 2017, "Architecture"),
    new(3, "Clean Architecture", "Robert C. Martin", 2017, "Architecture"),
    new(4, "ASP.NET Core in Action", "Andrew Lock", 2023, "Web"),
    new(5, "Distributed Systems", "Maarten van Steen", 2023, "Distributed")
};

app.MapGet("/", () => Results.Ok(new
{
    service = "BookGraphqlApi",
    graphqlEndpoint = "/graphql",
    supportedFields = new[] { "id", "title", "author", "year", "genre" }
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
        return [];

    return match.Groups["fields"].Value
        .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Distinct(StringComparer.Ordinal)
        .ToList();
}

static GraphqlResponse ExecuteQuery(string? query, List<Book> books)
{
    // Nac 1: Kiem tra truy van rong
    if (string.IsNullOrWhiteSpace(query))
        return GraphqlResponse.FromError("Truy van GraphQL khong duoc rong.");

    // Nac 2: Phan tich cu phap dang books { ... }
    var requestedFields = ParseBookFields(query);
    if (requestedFields.Count == 0)
        return GraphqlResponse.FromError("Truy van can co dang: query { books { id title } }.");

    // Nac 3: Kiem tra truong co trong luoc do hay khong (phan biet hoa thuong)
    var supportedFields = new HashSet<string>(StringComparer.Ordinal)
    {
        "id", "title", "author", "year", "genre"
    };
    var unsupported = requestedFields
        .Where(f => !supportedFields.Contains(f))
        .ToArray();

    if (unsupported.Length > 0)
        return GraphqlResponse.FromError(
            $"Truong khong ho tro: {string.Join(", ", unsupported)}. Cac truong ho tro: id, title, author, year, genre.");

    // Nac 4: Thuc thi resolver ShapeBook cho tung cuon sach
    var shaped = books.Select(b => ShapeBook(b, requestedFields)).ToArray();
    return GraphqlResponse.FromData(new() { ["books"] = shaped });
}

static Dictionary<string, object?> ShapeBook(Book book, List<string> fields)
{
    var shaped = new Dictionary<string, object?>();
    foreach (var field in fields)
    {
        shaped[field] = field switch
        {
            "id"     => book.Id,
            "title"  => book.Title,
            "author" => book.Author,
            "year"   => book.Year,
            "genre"  => book.Genre,
            _        => null
        };
    }
    return shaped;
}

record Book(int Id, string Title, string Author, int Year, string Genre);

record GraphqlRequest(string? Query);

sealed record GraphqlResponse(
    Dictionary<string, object?>? Data,
    string[]? Errors)
{
    [JsonIgnore]
    public bool HasErrors => Errors is { Length: > 0 };

    public static GraphqlResponse FromData(Dictionary<string, object?> data) => new(data, null);

    public static GraphqlResponse FromError(string message) => new(null, [message]);
}
