using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

var books = new List<Book>
{
    new(1, "C# in Depth", "Jon Skeet", 2019, "Programming"),
    new(2, "Designing Data-Intensive Applications", "Martin Kleppmann", 2017, "Architecture"),
    new(3, "Clean Code", "Robert C. Martin", 2008, "Programming"),
    new(4, "The Pragmatic Programmer", "David Thomas and Andrew Hunt", 2019, "Programming"),
    new(5, "Refactoring", "Martin Fowler", 2018, "Software Engineering"),
    new(6, "ASP.NET Core in Action", "Andrew Lock", 2023, "Web")
};
var booksLock = new object();

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

app.MapGet("/", () => Results.Ok(new
{
    service = "BookGraphqlApi",
    graphqlEndpoint = "/graphql"
}));

app.MapPost("/graphql", (GraphqlRequest request) =>
{
    var response = ExecuteRequest(request, books, booksLock);
    return response.Errors is { Length: > 0 }
        ? Results.BadRequest(response)
        : Results.Ok(response);
});

app.Run();

static GraphqlResponse ExecuteRequest(
    GraphqlRequest request,
    List<Book> books,
    object booksLock)
{
    if (string.IsNullOrWhiteSpace(request.Query))
    {
        return GraphqlResponse.FromError("Truy van GraphQL khong duoc rong.");
    }

    var booksMatch = Regex.Match(
        request.Query,
        @"^\s*(?:query(?:\s+[A-Za-z_][A-Za-z0-9_]*)?\s*)?\{\s*books(?:\s*\(\s*genre\s*:\s*""(?<genre>[^""]*)""\s*\))?\s*\{\s*(?<fields>[A-Za-z]+(?:\s+[A-Za-z]+)*)?\s*\}\s*\}\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    if (booksMatch.Success)
    {
        var fields = ParseFields(booksMatch.Groups["fields"].Value);
        var error = ValidateFields(fields);
        if (error is not null)
        {
            return GraphqlResponse.FromError(error);
        }

        var genre = booksMatch.Groups["genre"].Success
            ? booksMatch.Groups["genre"].Value
            : null;
        Book[] matchingBooks;
        lock (booksLock)
        {
            matchingBooks = books
                .Where(book => genre is null || string.Equals(book.Genre, genre, StringComparison.Ordinal))
                .ToArray();
        }

        return GraphqlResponse.FromData(new Dictionary<string, object?>
        {
            ["books"] = matchingBooks.Select(book => ShapeBook(book, fields)).ToArray()
        });
    }

    var bookMatch = Regex.Match(
        request.Query,
        @"^\s*(?:query(?:\s+[A-Za-z_][A-Za-z0-9_]*)?\s*)?(?:\(\s*\$id\s*:\s*ID!?\s*\)\s*)?\{\s*book\s*\(\s*id\s*:\s*(?<id>\$id|""\d+""|\d+)\s*\)\s*\{\s*(?<fields>[A-Za-z]+(?:\s+[A-Za-z]+)*)?\s*\}\s*\}\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    if (bookMatch.Success)
    {
        var fields = ParseFields(bookMatch.Groups["fields"].Value);
        var error = ValidateFields(fields);
        if (error is not null)
        {
            return GraphqlResponse.FromError(error);
        }

        var idText = bookMatch.Groups["id"].Value;
        if (idText == "$id")
        {
            if (!TryGetVariableId(request.Variables, out var id))
            {
                return GraphqlResponse.FromError("Bien $id phai la mot so nguyen.");
            }

            idText = id.ToString();
        }
        else
        {
            idText = idText.Trim('"');
        }

        if (!int.TryParse(idText, out var bookId))
        {
            return GraphqlResponse.FromError("ID sach khong hop le.");
        }

        Book? book;
        lock (booksLock)
        {
            book = books.FirstOrDefault(item => item.Id == bookId);
        }

        return GraphqlResponse.FromData(new Dictionary<string, object?>
        {
            ["book"] = book is null ? null : ShapeBook(book, fields)
        });
    }

    var mutationMatch = Regex.Match(
        request.Query,
        @"^\s*mutation(?:\s+[A-Za-z_][A-Za-z0-9_]*)?\s*\{\s*addBook\s*\(\s*(?<arguments>(?:title|author|year|genre)\s*:\s*(?:""(?:[^""\\]|\\[""\\])*""|-?\d+)(?:\s*,\s*(?:title|author|year|genre)\s*:\s*(?:""(?:[^""\\]|\\[""\\])*""|-?\d+))*)\s*\)\s*\{\s*(?<fields>[A-Za-z]+(?:\s+[A-Za-z]+)*)?\s*\}\s*\}\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    if (mutationMatch.Success)
    {
        var fields = ParseFields(mutationMatch.Groups["fields"].Value);
        var error = ValidateFields(fields);
        if (error is not null)
        {
            return GraphqlResponse.FromError(error);
        }

        if (!TryParseBookArguments(mutationMatch.Groups["arguments"].Value, out var title, out var author, out var year, out var genre, out error))
        {
            return GraphqlResponse.FromError(error!);
        }

        Book addedBook;
        lock (booksLock)
        {
            var nextId = books.Count == 0 ? 1 : books.Max(book => book.Id) + 1;
            addedBook = new Book(nextId, title, author, year, genre);
            books.Add(addedBook);
        }

        return GraphqlResponse.FromData(new Dictionary<string, object?>
        {
            ["addBook"] = ShapeBook(addedBook, fields)
        });
    }

    return GraphqlResponse.FromError(
        "Truy van khong dung dinh dang. Dung: query { books { id title } }.");
}

static List<string> ParseFields(string fields) =>
    fields.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Distinct(StringComparer.Ordinal)
        .ToList();

static string? ValidateFields(IReadOnlyList<string> fields)
{
    var supportedFields = new HashSet<string>(
        ["id", "title", "author", "year", "genre"],
        StringComparer.Ordinal);
    var unsupportedFields = fields
        .Where(field => !supportedFields.Contains(field))
        .ToArray();

    return unsupportedFields.Length == 0
        ? null
        : $"Truong khong ho tro: {string.Join(", ", unsupportedFields)}.";
}

static bool TryGetVariableId(JsonElement? variables, out int id)
{
    id = 0;
    if (variables is not { ValueKind: JsonValueKind.Object } variableObject
        || !variableObject.TryGetProperty("id", out var value))
    {
        return false;
    }

    return value.ValueKind switch
    {
        JsonValueKind.Number => value.TryGetInt32(out id),
        JsonValueKind.String => int.TryParse(value.GetString(), out id),
        _ => false
    };
}

static bool TryParseBookArguments(
    string arguments,
    out string title,
    out string author,
    out int? year,
    out string? genre,
    out string? error)
{
    title = string.Empty;
    author = string.Empty;
    year = null;
    genre = null;
    error = null;

    var argumentPattern = new Regex(
        @"(?<name>title|author|year|genre)\s*:\s*(?<value>""(?:[^""\\]|\\[""\\])*""|-?\d+)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    var matches = argumentPattern.Matches(arguments);
    var parsedArguments = new Dictionary<string, string>(StringComparer.Ordinal);
    foreach (Match match in matches)
    {
        var name = match.Groups["name"].Value;
        var value = match.Groups["value"].Value;
        if (!parsedArguments.TryAdd(name, value))
        {
            error = $"Tham so {name} bi lap.";
            return false;
        }
    }

    if (!parsedArguments.TryGetValue("title", out var titleValue)
        || !parsedArguments.TryGetValue("author", out var authorValue))
    {
        error = "Mutation addBook can co tham so title va author.";
        return false;
    }

    title = ParseStringArgument(titleValue);
    author = ParseStringArgument(authorValue);
    if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(author))
    {
        error = "title va author khong duoc de trong.";
        return false;
    }

    if (parsedArguments.TryGetValue("year", out var yearValue))
    {
        if (!int.TryParse(yearValue, out var parsedYear))
        {
            error = "Tham so year phai la so nguyen.";
            return false;
        }

        year = parsedYear;
    }

    if (parsedArguments.TryGetValue("genre", out var genreValue))
    {
        genre = ParseStringArgument(genreValue);
    }

    return true;
}

static string ParseStringArgument(string value) =>
    JsonSerializer.Deserialize<string>(value) ?? string.Empty;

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
            _ => throw new InvalidOperationException($"Unexpected validated field '{field}'.")
        };
    }

    return shapedBook;
}

sealed record Book(int Id, string Title, string Author, int? Year, string? Genre);

sealed record GraphqlRequest(string? Query, JsonElement? Variables);

sealed record GraphqlResponse(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    Dictionary<string, object?>? Data,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string[]? Errors)
{
    public static GraphqlResponse FromData(Dictionary<string, object?> data) => new(data, null);

    public static GraphqlResponse FromError(string message) => new(null, [message]);
}
