using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

// Bước 2: Kiểu dữ liệu C# và 5 cuốn sách mẫu trong bộ nhớ
var books = new List<Book>
{
    new(1, "C# in Depth", "Jon Skeet", 2019, "Programming"),
    new(2, "Designing Data-Intensive Applications", "Martin Kleppmann", 2017, "Architecture"),
    new(3, "Clean Code", "Robert C. Martin", 2008, "Programming"),
    new(4, "The Pragmatic Programmer", "Andrew Hunt", 2019, "Software Engineering"),
    new(5, "Domain-Driven Design", "Eric Evans", 2003, "Architecture")
};

// Bước 3: Điểm cuối GET / và POST /graphql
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

// Bước 4: Tách danh sách tên trường trong khối books { ... } bằng Regex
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

// Bước 5: Kiểm tra truy vấn theo 4 nấc
static GraphqlResponse ExecuteQuery(string? query, List<Book> books)
{
    // Nấc 1: Truy vấn rỗng hoặc chỉ toàn khoảng trắng
    if (string.IsNullOrWhiteSpace(query))
        return GraphqlResponse.FromError("Truy van GraphQL khong duoc rong.");

    // Nấc 2: Kiểm tra dạng books { ... }
    var requestedFields = ParseBookFields(query);
    if (requestedFields.Count == 0)
        return GraphqlResponse.FromError("Truy van can co dang: query { books { id title } }.");

    // Nấc 3: Kiểm tra tên trường có nằm trong lược đồ hỗ trợ hay không
    var supportedFields = new HashSet<string>(StringComparer.Ordinal)
    {
        "id", "title", "author", "year", "genre"
    };

    var unsupported = requestedFields
        .Where(f => !supportedFields.Contains(f))
        .ToArray();

    if (unsupported.Length > 0)
        return GraphqlResponse.FromError(
            $"Truong khong ho tro: {string.Join(", ", unsupported)}. Cac truong ho tro: id, title, author, year, genre");

    // Nấc 4: Định hình từng cuốn sách theo đúng trường được hỏi
    var shaped = books.Select(b => ShapeBook(b, requestedFields)).ToArray();
    return GraphqlResponse.FromData(new Dictionary<string, object?>
    {
        ["books"] = shaped
    });
}

// Bước 6: Bộ phân giải mức đối tượng - chỉ giữ các khóa được yêu cầu
static Dictionary<string, object?> ShapeBook(Book book, List<string> fields)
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
            _ => null
        };
    }

    return shaped;
}

record Book(int Id, string Title, string Author, int Year, string Genre);

record GraphqlRequest(string Query);

// Bước 7: Chuẩn phản hồi { data, errors }, ẩn HasErrors khỏi JSON để gọn đúng chuẩn bản học tập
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