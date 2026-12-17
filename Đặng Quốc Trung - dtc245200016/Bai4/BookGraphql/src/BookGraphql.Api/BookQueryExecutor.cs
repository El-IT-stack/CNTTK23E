using System.Text.RegularExpressions;

internal static partial class BookQueryExecutor
{
    private static readonly HashSet<string> SupportedFields =
    [
        "id", "title", "author", "year", "genre"
    ];

    internal static GraphqlExecutionResult ExecuteQuery(string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return Error("Truy van khong duoc de trong.");
        }

        var requestedFields = ParseBookFields(query);
        if (requestedFields is null)
        {
            return Error("Truy van khong dung dang books { ... }.");
        }

        var unsupportedField = requestedFields.FirstOrDefault(field => !SupportedFields.Contains(field));
        if (unsupportedField is not null)
        {
            return Error($"Truong khong ho tro: {unsupportedField}");
        }

        var data = new Dictionary<string, object?>
        {
            ["books"] = BookData.Books
                .Select(book => ShapeBook(book, requestedFields))
                .ToArray()
        };

        return new GraphqlExecutionResult(
            StatusCodes.Status200OK,
            new GraphqlResponse(data, null));
    }

    internal static Dictionary<string, object?> ShapeBook(
        Book book,
        IReadOnlyList<string> requestedFields)
    {
        var shapedBook = new Dictionary<string, object?>();

        foreach (var field in requestedFields)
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

    internal static IReadOnlyList<string>? ParseBookFields(string query)
    {
        var normalizedQuery = WhitespaceRegex().Replace(query, " ").Trim();
        var match = BooksSelectionRegex().Match(normalizedQuery);

        if (!match.Success)
        {
            return null;
        }

        var fields = match.Groups["fields"].Value
            .Split([' ', '\t', '\r', '\n', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        return fields.Length == 0 ? null : fields;
    }

    private static GraphqlExecutionResult Error(string message) =>
        new(
            StatusCodes.Status400BadRequest,
            new GraphqlResponse(null, [message]));

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();

    [GeneratedRegex(@"\bbooks\s*\{\s*(?<fields>[^{}]*)\}")]
    private static partial Regex BooksSelectionRegex();
}

internal sealed record GraphqlExecutionResult(int StatusCode, GraphqlResponse Response);
