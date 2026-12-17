using System.Text.RegularExpressions;

namespace BookGraphql.Api;

public sealed class BookGraphqlExecutor(IReadOnlyList<Book> books)
{
    private static readonly string[] SupportedFields = ["id", "title", "author", "year", "genre"];
    private static readonly Regex QueryPattern = new(
        @"^\s*(?:query(?:\s+\w+)?\s*)?\{\s*books\s*\{\s*(?<fields>[A-Za-z_][A-Za-z0-9_]*(?:\s+[A-Za-z_][A-Za-z0-9_]*)*)\s*\}\s*\}\s*$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public BookGraphqlResult ExecuteQuery(string query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return Error("Query must not be empty.");
        }

        var fields = ParseBookFields(query);
        if (fields is null)
        {
            return Error("Query format is invalid. Expected { books { field ... } }.");
        }

        var unsupportedFields = fields.Except(SupportedFields, StringComparer.Ordinal).ToArray();
        if (unsupportedFields.Length > 0)
        {
            return Error($"Unsupported field(s): {string.Join(", ", unsupportedFields)}.");
        }

        var shapedBooks = books.Select(book => ShapeBook(book, fields)).ToArray();
        return new BookGraphqlResult(StatusCodes.Status200OK,
            new { data = new Dictionary<string, object?> { ["books"] = shapedBooks } });
    }

    public static string[]? ParseBookFields(string query)
    {
        var match = QueryPattern.Match(query);
        return match.Success
            ? match.Groups["fields"].Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            : null;
    }

    private static Dictionary<string, object?> ShapeBook(Book book, IEnumerable<string> fields)
    {
        var values = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var field in fields)
        {
            values[field] = field switch
            {
                "id" => book.Id,
                "title" => book.Title,
                "author" => book.Author,
                "year" => book.Year,
                "genre" => book.Genre,
                _ => throw new InvalidOperationException($"Field was not validated: {field}")
            };
        }

        return values;
    }

    private static BookGraphqlResult Error(string message) =>
        new(StatusCodes.Status400BadRequest, new { errors = new[] { message } });
}

public sealed record BookGraphqlResult(int StatusCode, object Body);
