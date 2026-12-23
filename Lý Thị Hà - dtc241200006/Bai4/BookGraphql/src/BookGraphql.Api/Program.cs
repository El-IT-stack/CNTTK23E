using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

// 4.2.1: Du lieu mau – kho sach trong bo nho
var books = new List<Book>
{
    new(1, "C# in Depth", "Jon Skeet", 2019, "Programming"),
    new(2, "Designing Data-Intensive Applications", "Martin Kleppmann", 2017, "Architecture"),
    new(3, "The Pragmatic Programmer", "David Thomas", 2019, "Engineering"),
    new(4, "Clean Code", "Robert C. Martin", 2008, "Engineering"),
    new(5, "Learning GraphQL", "Eve Porcello", 2018, "Web")
};

app.MapGet("/", () => Results.Ok(new
{
    service = "BookGraphqlApi",
    graphqlEndpoint = "/graphql"
}));

// 4.2.4: Diem cuoi GraphQL duy nhat – nhan truy van, phan giai, tra ket qua
app.MapPost("/graphql", (GraphqlRequest request) =>
{
    var response = ExecuteQuery(request.Query, books);
    return response.HasErrors
        ? Results.BadRequest(response)
        : Results.Ok(response);
});

app.Run();

// 4.2.2 & 4.2.3: Phan giai truy van – doc danh sach truong, kiem tra hop le, tao du lieu dinh hinh
static GraphqlResponse ExecuteQuery(string? query, List<Book> books)
{
    // Nac 1: Kiem tra truy van rong
    if (string.IsNullOrWhiteSpace(query))
        return GraphqlResponse.FromError("Truy van GraphQL khong duoc rong.");

    // Nac 2: Trich xuat danh sach truong tu truy van
    var requestedFields = ParseBookFields(query);
    if (requestedFields.Count == 0)
        return GraphqlResponse.FromError("Truy van can co dang: query { books { id title } }.");

    // Nac 3: Doi chieu voi "luoc do" thu nho (phan biet hoa thuong Ordinal)
    var supportedFields = new HashSet<string>(StringComparer.Ordinal)
    {
        "id", "title", "author", "year", "genre"
    };

    var unsupported = requestedFields
        .Where(f => !supportedFields.Contains(f))
        .ToArray();

    if (unsupported.Length > 0)
        return GraphqlResponse.FromError(
            $"Truong khong ho tro: {string.Join(", ", unsupported)}. " +
            $"Cac truong ho tro: {string.Join(", ", supportedFields)}");

    // Nac 4: Dinh hinh tung cuon sach theo dung cac truong may khach chon
    var shaped = books
        .Select(b => ShapeBook(b, requestedFields))
        .ToArray();

    return GraphqlResponse.FromData(new Dictionary<string, object?>
    {
        ["books"] = shaped
    });
}

// 4.2.2 & 4.2.3: Trich xuat danh sach truong tu truy van dang query { books { ... } }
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

// 4.2.2: Dinh hinh doi tuong ket qua – chi giu lai cac truong may khach yeu cau (bo phan giai)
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

// 4.2.1: Kieu du lieu mien – tuong ung voi type Book trong luoc do GraphQL
record Book(int Id, string Title, string Author, int Year, string Genre);

// 4.2.4: Kieu du lieu nhan truy van tu may khach
record GraphqlRequest(string? Query);

// 4.2.4 & 4.2.5: Kieu phan hoi GraphQL – chua data khi thanh cong, errors khi that bai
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
