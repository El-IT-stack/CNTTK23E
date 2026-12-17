
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

// Du lieu sach mau
var books = new List<Book>
{
    new(1, "C# in Depth", "Jon Skeet", 2019, "Programming", 100),
    new(2, "Designing Data-Intensive Applications", "Martin Kleppmann", 2017, "Architecture", 100),
    new(3, "Clean Code", "Robert C. Martin", 2008, "Programming", 100),
    new(4, "The Pragmatic Programmer", "David Thomas", 2019, "Programming", 100),
    new(5, "Introduction to Algorithms", "Thomas H. Cormen", 2022, "Computer Science", 100)
};

// Trang kiem tra API
app.MapGet("/", () => Results.Ok(new
{
    service = "BookGraphqlApi",
    graphqlEndpoint = "/graphql"
}));

// Endpoint GraphQL
app.MapPost("/graphql", (GraphqlRequest request) =>
{
    var response = ExecuteQuery(request.Query, books);
    return response.HasErrors
        ? Results.BadRequest(response)
        : Results.Ok(response);
});

app.Run();

// Phan tich cac truong duoc yeu cau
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
        .Split(
            ' ',
            StringSplitOptions.RemoveEmptyEntries |
            StringSplitOptions.TrimEntries)
        .Distinct(StringComparer.Ordinal)
        .ToList();
}

// Xu ly truy van
static GraphqlResponse ExecuteQuery(string? query, List<Book> books)
{
    if (string.IsNullOrWhiteSpace(query))
    {
        return GraphqlResponse.FromError(
            "Truy van GraphQL khong duoc rong.");
    }

    var requestedFields = ParseBookFields(query);

    if (requestedFields.Count == 0)
    {
        return GraphqlResponse.FromError(
            "Truy van can co dang: query { books { id title } }.");
    }

    // Cac truong duoc ho tro
    var supportedFields = new HashSet<string>(StringComparer.Ordinal)
    {
        "id",
        "title",
        "author",
        "year",
        "genre",
        "maxPoints"
    };

    var unsupported = requestedFields
        .Where(f => !supportedFields.Contains(f))
        .ToArray();

    if (unsupported.Length > 0)
    {
        return GraphqlResponse.FromError(
            $"Truong khong ho tro: {string.Join(", ", unsupported)}. " +
            "Cac truong ho tro: id, title, author, year, genre, maxPoints");
    }

    var shaped = books
        .Select(b => ShapeBook(b, requestedFields))
        .ToArray();

    return GraphqlResponse.FromData(
        new Dictionary<string, object?>
        {
            ["books"] = shaped
        });
}

// Chi tra ve cac truong duoc yeu cau
static Dictionary<string, object?> ShapeBook(
    Book book,
    List<string> fields)
{
    var shaped = new Dictionary<string, object?>();

    foreach (var field in fields)
    {
        shaped[field] = field switch
        {
            "id" => book.Id,
            "title" => book.Title,
            "author" => book.Author,
            "year" => book.Year,
            "genre" => book.Genre,
            "maxPoints" => book.MaxPoints,
            _ => null
        };
    }

    return shaped;
}

// Model Book
record Book(
    int Id,
    string Title,
    string Author,
    int Year,
    string Genre,
    int MaxPoints);

// Du lieu nhan tu Client
record GraphqlRequest(string Query);

// Ket qua GraphQL
sealed record GraphqlResponse(
    Dictionary<string, object?>? Data,
    string[]? Errors)
{
    [JsonIgnore]
    public bool HasErrors => Errors is { Length: > 0 };

    public static GraphqlResponse FromData(
        Dictionary<string, object?> data)
        => new(data, null);

    public static GraphqlResponse FromError(string message)
        => new(null, [message]);
}
