using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls("http://localhost:5200");

var app = builder.Build();

var books = new List<Book>
{
    new(1, "Clean Code", "Robert C. Martin", 2008, "Software Engineering"),
    new(2, "Designing Web APIs", "Brenda Jin", 2018, "Web"),
    new(3, "ASP.NET Core in Action", "Andrew Lock", 2023, "Web"),
    new(4, "Designing Data-Intensive Applications", "Martin Kleppmann", 2017, "Distributed Systems"),
    new(5, "The Pragmatic Programmer", "David Thomas", 2019, "Software Engineering")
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

static GraphqlResponse ExecuteQuery(string? query, IReadOnlyList<Book> books)
{
    // Nấc 1: Kiểm tra truy vấn rỗng/null
    if (string.IsNullOrWhiteSpace(query))
    {
        return GraphqlResponse.FromError("Truy van GraphQL khong duoc rong.");
    }

    // Nấc 2: Phân tích cú pháp books { ... } và danh sách trường
    var fields = ParseBookFields(query);
    if (fields is null || fields.Count == 0)
    {
        return GraphqlResponse.FromError("Truy van can co dang: query { books { id title } }.");
    }

    // Nấc 3: Kiểm tra tên trường hợp lệ (phân biệt hoa thường theo Ordinal)
    HashSet<string> supportedFields = new(StringComparer.Ordinal)
    {
        "id",
        "title",
        "author",
        "year",
        "genre"
    };

    var unsupportedFields = fields
        .Where(field => !supportedFields.Contains(field))
        .ToArray();

    if (unsupportedFields.Length > 0)
    {
        return GraphqlResponse.FromError($"Truong khong ho tro: {string.Join(", ", unsupportedFields)}.");
    }

    // Nấc 4: Định hình dữ liệu sách theo đúng tập trường yêu cầu
    var shaped = books
        .Select(book => ShapeBook(book, fields))
        .ToList();

    return GraphqlResponse.FromData(new() { ["books"] = shaped });
}

static List<string>? ParseBookFields(string query)
{
    var match = BookQueryRegex.QueryPattern().Match(query);
    if (!match.Success)
    {
        return null;
    }

    return match.Groups[1].Value
        .Split([' ', '\t', '\r', '\n', ','], StringSplitOptions.RemoveEmptyEntries)
        .Distinct(StringComparer.Ordinal)
        .ToList();
}

static Dictionary<string, object?> ShapeBook(Book book, IReadOnlyList<string> fields)
{
    var result = new Dictionary<string, object?>(StringComparer.Ordinal);

    foreach (var field in fields)
    {
        result[field] = field switch
        {
            "id" => book.Id,
            "title" => book.Title,
            "author" => book.Author,
            "year" => book.Year,
            "genre" => book.Genre,
            _ => null
        };
    }

    return result;
}

static partial class BookQueryRegex
{
    [GeneratedRegex(
        @"^\s*(?:query(?:\s+[A-Za-z_]\w*)?\s*)?\{\s*books\s*\{([^{}]*)\}\s*\}\s*$",
        RegexOptions.IgnoreCase)]
    public static partial Regex QueryPattern();
}

public sealed record Book(int Id, string Title, string Author, int Year, string Genre);

public sealed record GraphqlRequest(string? Query);

public sealed record GraphqlResponse(Dictionary<string, object?>? Data, string[]? Errors)
{
    [JsonIgnore]
    public bool HasErrors => Errors is { Length: > 0 };

    public static GraphqlResponse FromData(Dictionary<string, object?> data) =>
        new(Data: data, Errors: null);

    public static GraphqlResponse FromError(params string[] errors) =>
        new(Data: null, Errors: errors);
}
