using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

// Bước 2: Dữ liệu mẫu 5 cuốn sách trong bộ nhớ (thay cho CSDL)
var books = new List<Book>
{
    new(1, "C# in Depth", "Jon Skeet", 2019, "Programming"),
    new(2, "Designing Data-Intensive Applications", "Martin Kleppmann", 2017, "Architecture"),
    new(3, "Clean Architecture", "Robert C. Martin", 2017, "Architecture"),
    new(4, "Distributed Systems", "Maarten van Steen", 2023, "Distributed"),
    new(5, "ASP.NET Core in Action", "Andrew Lock", 2023, "Web")
};

// Bước 3: Endpoint giới thiệu dịch vụ
app.MapGet("/", () => Results.Ok(new
{
    service = "BookGraphqlApi",
    graphqlEndpoint = "/graphql"
}));

// Bước 3 & 5: Một điểm cuối duy nhất POST /graphql nhận mọi truy vấn
app.MapPost("/graphql", (GraphqlRequest request) =>
{
    var response = ExecuteQuery(request.Query, books);
    return response.HasErrors
        ? Results.BadRequest(response)
        : Results.Ok(response);
});

app.Run();

// Bước 5: Kiểm tra truy vấn theo 4 nấc, sai ở nấc nào trả lỗi ngay ở nấc đó
static GraphqlResponse ExecuteQuery(string? query, List<Book> books)
{
    // Nấc 1: Truy vấn rỗng?
    if (string.IsNullOrWhiteSpace(query))
        return GraphqlResponse.FromError("Truy van GraphQL khong duoc rong.");

    // Nấc 2: Đúng dạng "books { ... }"?
    var requestedFields = ParseBookFields(query);
    if (requestedFields.Count == 0)
        return GraphqlResponse.FromError("Truy van can co dang: query { books { id title } }.");

    // Nấc 3: Các trường có nằm trong lược đồ (phân biệt hoa thường)?
    var supportedFields = new HashSet<string>(StringComparer.Ordinal)
        { "id", "title", "author", "year", "genre" };
    var unsupported = requestedFields
        .Where(f => !supportedFields.Contains(f))
        .ToArray();
    if (unsupported.Length > 0)
        return GraphqlResponse.FromError(
            $"Truong khong ho tro: {string.Join(", ", unsupported)}. Cac truong ho tro: id, title, author, year, genre");

    // Nấc 4: Định hình từng cuốn sách theo đúng trường được hỏi
    var shaped = books.Select(b => ShapeBook(b, requestedFields)).ToArray();
    return GraphqlResponse.FromData(new() { ["books"] = shaped });
}

// Bước 6: Bộ phân giải mức đối tượng, chỉ giữ lại các khóa được hỏi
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

// Bước 4: Đọc danh sách tên trường từ truy vấn dạng "books { ... }"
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

// Bước 2, 3 & 5: Record dữ liệu, yêu cầu và phản hồi GraphQL
record Book(int Id, string Title, string Author, int Year, string Genre);
record GraphqlRequest(string? Query);

sealed record GraphqlResponse(
    Dictionary<string, object?>? Data,
    string[]? Errors)
{
    [JsonIgnore]
    public bool HasErrors => Errors is { Length: > 0 };

    public static GraphqlResponse FromData(Dictionary<string, object?> data)
        => new(data, null);

    public static GraphqlResponse FromError(string message)
        => new(null, [message]);
}
