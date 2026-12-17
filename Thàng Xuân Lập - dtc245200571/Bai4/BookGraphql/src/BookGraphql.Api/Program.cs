using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls("http://localhost:5200");

var app = builder.Build();

List<Book> books =
[
    new(1, "C# in Depth", "Jon Skeet", 2019, "Programming"),
    new(2, "Clean Code", "Robert C. Martin", 2008, "Software Engineering"),
    new(3, "Designing Data-Intensive Applications", "Martin Kleppmann", 2017, "Distributed Systems"),
    new(4, "Domain-Driven Design", "Eric Evans", 2003, "Architecture"),
    new(5, "ASP.NET Core in Action", "Andrew Lock", 2023, "Web Development")
];

app.MapGet("/", () => Results.Ok(new
{
    service = "BookGraphqlApi",
    graphqlEndpoint = "/graphql"
}));

app.MapPost("/graphql", (GraphqlRequest? request) =>
{
    var (isValid, response) = ExecuteQuery(request?.Query, books);
    return isValid ? Results.Ok(response) : Results.BadRequest(response);
});

app.Run();

static (bool IsValid, GraphqlResponse Response) ExecuteQuery(string? query, List<Book> books)
{
    // Nac 1: Kiem tra query rong hoac null
    if (string.IsNullOrWhiteSpace(query))
    {
        return (false, new GraphqlResponse(
            Errors: [new GraphqlError("Query khong duoc de trong.")]));
    }

    // Nac 2: Kiem tra truy van co dung dang books { ... } hay khong
    var fields = ParseBookFields(query);
    if (fields.Count == 0)
    {
        return (false, new GraphqlResponse(
            Errors: [new GraphqlError("Truy van khong hop le. Dung dinh dang: query { books { id title ... } }.")]));
    }

    // Nac 3: Kiem tra cac truong co nam trong danh sach ho tro hay khong
    HashSet<string> allowedFields = ["id", "title", "author", "year", "genre"];
    var unsupported = fields.Where(f => !allowedFields.Contains(f)).ToList();
    if (unsupported.Count > 0)
    {
        return (false, new GraphqlResponse(
            Errors: [new GraphqlError($"Truong khong ho tro: {string.Join(", ", unsupported)}.")]));
    }

    // Nac 4: Neu hop le, goi ShapeBook va tao ket qua
    var shapedBooks = books.Select(book => ShapeBook(book, fields)).ToList();
    return (true, new GraphqlResponse(Data: new { books = shapedBooks }));
}

static List<string> ParseBookFields(string query)
{
    var normalized = Regex.Replace(query, @"\s+", " ").Trim();
    var match = Regex.Match(normalized, @"^(?:query\s*)?\{\s*books\s*\{\s*(?<fields>[^{}]+?)\s*\}\s*\}$");
    if (!match.Success)
    {
        return [];
    }

    return match.Groups["fields"].Value
        .Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .Distinct()
        .ToList();
}

static Dictionary<string, object?> ShapeBook(Book book, List<string> fields)
{
    var result = new Dictionary<string, object?>();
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

record Book(int Id, string Title, string Author, int Year, string Genre);
record GraphqlRequest(string? Query);
record GraphqlError(string Message);
record GraphqlResponse(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] object? Data = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] List<GraphqlError>? Errors = null);

static class BookSchema
{
    public const string Sdl = """
        type Book {
            id: ID!
            title: String!
            author: String!
            year: Int
            genre: String
        }

        type Query {
            books: [Book!]!
        }
        """;
}
