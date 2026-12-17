using System.Text.RegularExpressions;

var builder = WebApplication.CreateBuilder(args);
if (builder.Configuration["urls"] is null)
    builder.WebHost.UseUrls("http://localhost:5200");
var app = builder.Build();

app.MapGet("/", () => Results.Ok(new { service = "BookGraphqlApi", graphqlEndpoint = "/graphql" }));
app.MapPost("/graphql", (GraphqlRequest request) =>
{
    var response = ExecuteQuery(request.Query, BookStore.Books);
    return response.HasErrors ? Results.BadRequest(response) : Results.Ok(response);
});
app.Run();

// Cố ý giữ Regex theo phần 2 của đề: đây không phải parser GraphQL đầy đủ.
static List<string> ParseBookFields(string query)
{
    var normalized = Regex.Replace(query, @"\s+", " ");
    var match = Regex.Match(normalized,
        @"books\s*\{\s*(?<fields>[A-Za-z\s]+?)\s*\}", RegexOptions.IgnoreCase);
    return match.Success
        ? match.Groups["fields"].Value
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.Ordinal).ToList()
        : [];
}

static GraphqlResponse ExecuteQuery(string? query, IReadOnlyList<Book> books)
{
    if (string.IsNullOrWhiteSpace(query))
        return GraphqlResponse.FromError("Truy van GraphQL khong duoc rong.");
    var fields = ParseBookFields(query);
    if (fields.Count == 0)
        return GraphqlResponse.FromError("Truy van can co dang: query { books { id title } }.");
    string[] supported = ["id", "title", "author", "year", "genre"];
    var unsupported = fields.Except(supported, StringComparer.Ordinal).ToArray();
    if (unsupported.Length > 0)
        return GraphqlResponse.FromError($"Truong khong ho tro: {string.Join(", ", unsupported)}. Cac truong ho tro: {string.Join(", ", supported)}.");
    var shaped = books.Select(book => ShapeBook(book, fields)).ToArray();
    return GraphqlResponse.FromData(new() { ["books"] = shaped });
}

static Dictionary<string, object?> ShapeBook(Book book, IReadOnlyList<string> fields)
{
    var shaped = new Dictionary<string, object?>();
    foreach (var field in fields)
        shaped[field] = field switch
        {
            "id" => book.Id,
            "title" => book.Title,
            "author" => book.Author,
            "year" => book.Year,
            "genre" => book.Genre,
            _ => null
        };
    return shaped;
}
