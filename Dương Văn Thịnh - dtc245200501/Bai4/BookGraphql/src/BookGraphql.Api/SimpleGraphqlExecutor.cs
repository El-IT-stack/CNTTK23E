using System.Text.Json;
using System.Text.Json.Serialization;

namespace BookGraphql.Api;

internal sealed record Book(int Id, string Title, string Author, int Year, string Genre);
internal sealed record GraphqlRequest(string? Query);
internal sealed record GraphqlResponse(object? Data,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] List<GraphqlError>? Errors = null);
internal sealed record GraphqlError(string Message);
internal sealed record Field(string Name, string Alias, Dictionary<string, object?> Arguments, List<Field> Children);

internal sealed class SimpleGraphqlExecutor(List<Book> books)
{
    private static readonly HashSet<string> BookFields = new(StringComparer.Ordinal)
        { "id", "title", "author", "year", "genre" };

    public GraphqlResponse Execute(string? query)
    {
        if (string.IsNullOrWhiteSpace(query)) return Error("Truy van GraphQL khong duoc rong.");
        try
        {
            var roots = new QueryParser(query).Parse();
            if (roots.Count == 0) return Error("Truy van khong co truong nao.");
            var data = new Dictionary<string, object?>();
            foreach (var root in roots)
            {
                if (root.Name is not ("books" or "book")) return Error($"Truong khong ho tro: {root.Name}.");
                if (root.Children.Count == 0) return Error($"Truong {root.Name} can co cac truong con.");
                var unknownField = root.Children.FirstOrDefault(f => !BookFields.Contains(f.Name));
                if (unknownField is not null) return Error($"Truong khong ho tro: {unknownField.Name}. Cac truong ho tro: id, title, author, year, genre.");
                if (root.Children.Any(f => f.Children.Count > 0)) return Error("Truong sach khong co truong long nhau.");

                object? value;
                if (root.Name == "books")
                {
                    var unsupportedArgument = root.Arguments.Keys.FirstOrDefault(k => k is not ("genre" or "author" or "minYear" or "maxYear"));
                    if (unsupportedArgument is not null) return Error($"Tham so khong ho tro: {unsupportedArgument}.");
                    var filtered = books.AsEnumerable();
                    if (root.Arguments.TryGetValue("genre", out var genre))
                    {
                        if (genre is not string genreValue) return Error("Tham so genre phai la chuoi.");
                        filtered = filtered.Where(b => string.Equals(b.Genre, genreValue, StringComparison.OrdinalIgnoreCase));
                    }
                    if (root.Arguments.TryGetValue("author", out var author))
                    {
                        if (author is not string authorValue) return Error("Tham so author phai la chuoi.");
                        filtered = filtered.Where(b => string.Equals(b.Author, authorValue, StringComparison.OrdinalIgnoreCase));
                    }
                    if (root.Arguments.TryGetValue("minYear", out var minYear))
                    {
                        if (minYear is not int min) return Error("Tham so minYear phai la so nguyen.");
                        filtered = filtered.Where(b => b.Year >= min);
                    }
                    if (root.Arguments.TryGetValue("maxYear", out var maxYear))
                    {
                        if (maxYear is not int max) return Error("Tham so maxYear phai la so nguyen.");
                        filtered = filtered.Where(b => b.Year <= max);
                    }
                    value = filtered.Select(b => Shape(b, root.Children)).ToList();
                }
                else
                {
                    var unsupportedArgument = root.Arguments.Keys.FirstOrDefault(k => k != "id");
                    if (unsupportedArgument is not null) return Error($"Tham so khong ho tro: {unsupportedArgument}.");
                    if (!root.Arguments.TryGetValue("id", out var id) || id is not int bookId)
                        return Error("Truong book can doi so id la so nguyen.");
                    var book = books.FirstOrDefault(b => b.Id == bookId);
                    value = book is null ? null : Shape(book, root.Children);
                }
                data[root.Alias] = value;
            }
            return new GraphqlResponse(data);
        }
        catch (FormatException ex) { return Error(ex.Message); }
    }

    private static Dictionary<string, object?> Shape(Book book, IReadOnlyList<Field> fields)
    {
        var result = new Dictionary<string, object?>();
        foreach (var field in fields)
        {
            result[field.Alias] = field.Name switch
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

    private static GraphqlResponse Error(string message) => new(null, [new GraphqlError(message)]);
}

internal sealed class QueryParser(string source)
{
    private int _position;

    public List<Field> Parse()
    {
        SkipSpace();
        if (PeekName() == "query")
        {
            ReadName(); SkipSpace();
            if (Peek() != '{') ReadName();
        }
        var selection = ParseSelectionSet();
        SkipSpace();
        if (_position != source.Length) throw Error("Co ky tu khong hop le sau truy van.");
        return selection;
    }

    private List<Field> ParseSelectionSet()
    {
        Expect('{'); var fields = new List<Field>(); SkipSpace();
        while (Peek() != '}')
        {
            if (Peek() == '\0') throw Error("Truy van thieu dau }.");
            var first = ReadName(); SkipSpace(); var name = first; var alias = first;
            if (TryRead(':')) { alias = first; name = ReadName(); SkipSpace(); }
            var arguments = TryRead('(') ? ParseArguments() : new Dictionary<string, object?>();
            fields.Add(new Field(name, alias, arguments, Peek() == '{' ? ParseSelectionSet() : []));
            SkipSpace();
        }
        Expect('}'); return fields;
    }

    private Dictionary<string, object?> ParseArguments()
    {
        var values = new Dictionary<string, object?>(StringComparer.Ordinal); SkipSpace();
        while (Peek() != ')')
        {
            if (Peek() == '\0') throw Error("Thieu dau dong doi so ).");
            var key = ReadName(); SkipSpace(); Expect(':'); SkipSpace();
            object? value = Peek() switch
            {
                '"' => ReadString(),
                't' when ReadKeyword("true") => true,
                'f' when ReadKeyword("false") => false,
                'n' when ReadKeyword("null") => null,
                '-' or >= '0' and <= '9' => ReadInteger(),
                _ => throw Error("Gia tri doi so khong hop le.")
            };
            values[key] = value; SkipSpace();
        }
        Expect(')'); return values;
    }

    private int ReadInteger()
    {
        var start = _position;
        if (PeekRaw() == '-') _position++;
        while (char.IsDigit(PeekRaw())) _position++;
        return int.TryParse(source[start.._position], out var value) ? value : throw Error("So nguyen khong hop le.");
    }

    private string ReadString()
    {
        var start = _position++;
        while (_position < source.Length)
        {
            if (source[_position] == '\\') { _position += 2; continue; }
            if (source[_position++] == '"')
            {
                try { return JsonSerializer.Deserialize<string>(source[start.._position])!; }
                catch (JsonException) { throw Error("Chuoi khong hop le."); }
            }
        }
        throw Error("Chuoi chua dong dau ngoac kep.");
    }

    private bool ReadKeyword(string word)
    {
        if (!source.AsSpan(_position).StartsWith(word, StringComparison.Ordinal)) return false;
        _position += word.Length; return true;
    }

    private string? PeekName()
    {
        SkipSpace(); var start = _position;
        while (char.IsLetterOrDigit(PeekRaw()) || PeekRaw() == '_') _position++;
        var result = source[start.._position]; _position = start;
        return result.Length == 0 ? null : result;
    }

    private string ReadName()
    {
        SkipSpace(); var start = _position;
        if (!(char.IsLetter(PeekRaw()) || PeekRaw() == '_')) throw Error("Mong doi ten truong.");
        _position++;
        while (char.IsLetterOrDigit(PeekRaw()) || PeekRaw() == '_') _position++;
        return source[start.._position];
    }

    private char Peek() { SkipSpace(); return PeekRaw(); }
    private char PeekRaw() => _position < source.Length ? source[_position] : '\0';
    private bool TryRead(char value) { SkipSpace(); if (PeekRaw() != value) return false; _position++; return true; }
    private void Expect(char value) { if (!TryRead(value)) throw Error($"Mong doi ky tu '{value}'."); }
    private void SkipSpace() { while (_position < source.Length && (char.IsWhiteSpace(source[_position]) || source[_position] == ',')) _position++; }
    private FormatException Error(string message) => new($"{message} (vi tri {_position}).");
}
