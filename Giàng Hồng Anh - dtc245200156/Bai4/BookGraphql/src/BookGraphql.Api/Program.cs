using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

// Dữ liệu mẫu trong bộ nhớ từ Bước 2
var books = new List<Book>
{
    new(1, "C# in Depth", "Jon Skeet", 2019, "Programming"),
    new(2, "Designing Data-Intensive Applications", "Martin Kleppmann", 2017, "Architecture"),
    new(3, "Clean Code", "Robert C. Martin", 2008, "Software Engineering"),
    new(4, "The Pragmatic Programmer", "Andrew Hunt", 1999, "Software Engineering"),
    new(5, "Refactoring", "Martin Fowler", 2018, "Programming")
};

app.MapGet("/", () => Results.Ok(new {
    service = "BookGraphqlApi", graphqlEndpoint = "/graphql" }));

// Endpoint POST "/graphql" nhận mọi truy vấn (Bước 3 & Bước 5)
app.MapPost("/graphql", (GraphqlRequest request) =>
{
    var response = ExecuteQuery(request.Query, books);
    return response.HasErrors
        ? Results.BadRequest(response)
        : Results.Ok(response);
});

app.Run();

// --- BƯỚC 5: HÀM THỰC THI & KIỂM TRA 4 NẤC ---
static GraphqlResponse ExecuteQuery(string? query, List<Book> books)
{
    // Nấc 1: Kiểm tra truy vấn rỗng
    if (string.IsNullOrWhiteSpace(query))
        return GraphqlResponse.FromError("Truy van GraphQL khong duoc rong.");

    // Nấc 2: Phân tích và kiểm tra cú pháp books { ... }
    var requestedFields = ParseBookFields(query);
    if (requestedFields.Count == 0)
        return GraphqlResponse.FromError("Truy van can co dang: query { books { id title } }");

    // Nấc 3: Kiểm tra tên trường có nằm trong lược đồ hợp lệ không
    var supportedFields = new HashSet<string>(StringComparer.Ordinal)
        { "id", "title", "author", "year", "genre" };
    var unsupported = requestedFields
        .Where(f => !supportedFields.Contains(f)).ToArray();
    if (unsupported.Length > 0)
        return GraphqlResponse.FromError($"Truong khong ho tro: {string.Join(", ", unsupported)}");

    // Nấc 4: Định hình từng cuốn sách theo đúng danh sách trường yêu cầu
    var shaped = books.Select(b => ShapeBook(b, requestedFields)).ToArray();
    return GraphqlResponse.FromData(new() { ["books"] = shaped });
}

// --- BƯỚC 6: HÀM ĐỊNH HÌNH DỮ LIỆU ---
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

// --- BƯỚC 4: HÀM PHÂN TÍCH TRUY VẤN ---
static List<string> ParseBookFields(string query)
{
    var normalized = Regex.Replace(query, @"\s+", " ");
    var match = Regex.Match(normalized,
        @"books\s*\{\s*(?<fields>[A-Za-z\s]+?)\s*\}",
        RegexOptions.IgnoreCase);

    if (!match.Success)
        return [];

    return match.Groups["fields"].Value
        .Split(' ', StringSplitOptions.RemoveEmptyEntries
                  | StringSplitOptions.TrimEntries)
        .Distinct(StringComparer.Ordinal)
        .ToList();
}

// --- CÁC KIỂU DỮ LIỆU RECORD (Cập nhật chuẩn Bước 7) ---
record Book(int Id, string Title, string Author, int Year, string Genre);
record GraphqlRequest(string Query);

sealed record GraphqlResponse(
    Dictionary<string, object?>? Data,
    string[]? Errors)
{
    [JsonIgnore]
    public bool HasErrors => Errors is { Length: > 0 };

    public static GraphqlResponse FromData(
        Dictionary<string, object?> data) => new(data, null);

    public static GraphqlResponse FromError(string message)
        => new(null, [message]);
}