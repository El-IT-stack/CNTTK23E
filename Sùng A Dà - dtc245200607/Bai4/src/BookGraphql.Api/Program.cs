using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

var books = new List<Book>
{
    new(1, "C# in Depth", "Jon Skeet", 2019, "Programming"),
    new(2, "Designing Data-Intensive Applications", "Martin Kleppmann", 2017, "Architecture"),
    new(3, "Clean Code", "Robert C. Martin", 2008, "Software Engineering"),
    new(4, "The Pragmatic Programmer", "Andrew Hunt and David Thomas", 1999, "Programming"),
    new(5, "Refactoring", "Martin Fowler", 2018, "Software Engineering")
};

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

app.MapGet("/", () => Results.Ok(new
{
    service = "BookGraphqlApi",
    graphqlEndpoint = "/graphql"
}));

app.MapPost("/graphql", (GraphqlRequest? request) =>
{
    GraphqlResponse response;
    try
    {
        response = ExecuteQuery(request?.Query, request?.Variables, books);
    }
    catch (ArgumentException exception)
    {
        response = GraphqlResponse.FromError(exception.Message);
    }
    return response.HasErrors
        ? Results.BadRequest(response)
        : Results.Ok(response);
});

app.Run();

static GraphqlResponse ExecuteQuery(string? query, System.Text.Json.JsonElement? variables, List<Book> books)
{
    if (string.IsNullOrWhiteSpace(query))
        return GraphqlResponse.FromError("Truy van GraphQL khong duoc rong.");

    var isMutation = Regex.IsMatch(query, @"\bmutation\b", RegexOptions.CultureInvariant);
    var rootMatch = Regex.Match(query,
        @"(?:(?<alias>[A-Za-z_][A-Za-z0-9_]*)\s*:\s*)?(?<root>books|book|addBook)\s*(?:\((?<args>[^)]*)\))?\s*\{(?<fields>[^{}]+)\}",
        RegexOptions.CultureInvariant);
    if (!rootMatch.Success)
        return GraphqlResponse.FromError(
            "Truy van can co dang: query { books { id title } }.");

    var root = rootMatch.Groups["root"].Value;
    if (isMutation && root != "addBook")
        return GraphqlResponse.FromError($"Mutation khong ho tro: {root}.");
    if (!isMutation && root == "addBook")
        return GraphqlResponse.FromError("addBook chi dung trong mutation.");

    var requestedFields = Regex.Split(rootMatch.Groups["fields"].Value, @"\s+")
        .Where(field => !string.IsNullOrWhiteSpace(field))
        .Distinct(StringComparer.Ordinal).ToList();

    var supportedFields = new HashSet<string>(StringComparer.Ordinal)
    {
        "id", "title", "author", "year", "genre"
    };

    var unsupportedFields = requestedFields
        .Where(field => !supportedFields.Contains(field))
        .ToArray();

    if (unsupportedFields.Length > 0)
        return GraphqlResponse.FromError($"Trường không được hỗ trợ: {string.Join(", ", unsupportedFields)}.");

    var arguments = ParseArguments(rootMatch.Groups["args"].Value, variables);
    object? value;
    if (root == "addBook")
    {
        var added = new Book(
            books.Max(book => book.Id) + 1,
            RequiredArgument<string>(arguments, "title"),
            RequiredArgument<string>(arguments, "author"),
            RequiredArgument<int>(arguments, "year"),
            RequiredArgument<string>(arguments, "genre"));
        books.Add(added);
        value = ShapeBook(added, requestedFields);
    }
    else if (root == "book")
    {
        var id = RequiredArgument<int>(arguments, "id");
        var book = books.FirstOrDefault(book => book.Id == id);
        value = book is null ? null : ShapeBook(book, requestedFields);
    }
    else
    {
        var matchingBooks = books.AsEnumerable();
        if (arguments.TryGetValue("genre", out var genre))
            matchingBooks = matchingBooks.Where(book => string.Equals(book.Genre, genre?.ToString(), StringComparison.Ordinal));
        value = matchingBooks.Select(book => ShapeBook(book, requestedFields)).ToArray();
    }

    return GraphqlResponse.FromData(new Dictionary<string, object?>
    {
        [string.IsNullOrEmpty(rootMatch.Groups["alias"].Value) ? root : rootMatch.Groups["alias"].Value] = value
    });
}

static Dictionary<string, object?> ParseArguments(string text, System.Text.Json.JsonElement? variables)
{
    var result = new Dictionary<string, object?>(StringComparer.Ordinal);
    foreach (Match match in Regex.Matches(text,
        "(?<name>[A-Za-z_][A-Za-z0-9_]*)\\s*:\\s*(?:\"(?<string>(?:\\\\.|[^\"])*)\"|(?<variable>\\$[A-Za-z_][A-Za-z0-9_]*)|(?<literal>[-A-Za-z0-9_.]+))"))
    {
        var name = match.Groups["name"].Value;
        if (match.Groups["variable"].Success)
        {
            var variableName = match.Groups["variable"].Value[1..];
            if (variables is not { ValueKind: System.Text.Json.JsonValueKind.Object } json || !json.TryGetProperty(variableName, out var item))
                throw new ArgumentException($"Khong co variable ${variableName}.");
            result[name] = item.ValueKind switch
            {
                System.Text.Json.JsonValueKind.String => item.GetString(),
                System.Text.Json.JsonValueKind.Number => item.GetInt32(),
                System.Text.Json.JsonValueKind.True => true,
                System.Text.Json.JsonValueKind.False => false,
                _ => null
            };
        }
        else if (match.Groups["string"].Success)
            result[name] = System.Text.Json.JsonSerializer.Deserialize<string>($"\"{match.Groups["string"].Value}\"");
        else if (int.TryParse(match.Groups["literal"].Value, out var number))
            result[name] = number;
        else result[name] = match.Groups["literal"].Value;
    }
    return result;
}

static T RequiredArgument<T>(Dictionary<string, object?> arguments, string name) =>
    arguments.TryGetValue(name, out var value) && value is not null
        ? (T)Convert.ChangeType(value, typeof(T), System.Globalization.CultureInfo.InvariantCulture)
        : throw new ArgumentException($"Thieu argument '{name}'.");

static Dictionary<string, object?> ShapeBook(Book book, IReadOnlyList<string> fields)
{
    var shapedBook = new Dictionary<string, object?>();

    foreach (var field in fields)
    {
        shapedBook[field] = field switch
        {
            "id" => book.Id,
            "title" => book.Title,
            "author" => book.Author,
            "year" => book.Year,
            "genre" => book.Genre,
            _ => null
        };
    }

    return shapedBook;
}

record Book(int Id, string Title, string Author, int Year, string Genre);
record GraphqlRequest(string? Query, System.Text.Json.JsonElement? Variables);

sealed record GraphqlResponse(Dictionary<string, object?>? Data, string[]? Errors)
{
    [JsonIgnore]
    public bool HasErrors => Errors is { Length: > 0 };

    public static GraphqlResponse FromData(Dictionary<string, object?> data) => new(data, null);
    public static GraphqlResponse FromError(string message) => new(null, [message]);
}
