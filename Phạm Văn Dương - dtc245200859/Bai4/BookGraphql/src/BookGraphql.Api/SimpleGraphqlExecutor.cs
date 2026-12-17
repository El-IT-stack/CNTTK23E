using System.Text.Json;
using System.Text.Json.Serialization;

public sealed class SimpleGraphqlExecutor
{
    private static readonly HashSet<string> SupportedFields = ["id", "title", "author", "year", "genre"];
    private readonly BookStore _store;

    public SimpleGraphqlExecutor(BookStore store) => _store = store;

    public GraphqlResponse Execute(string? query, IReadOnlyDictionary<string, JsonElement>? variables)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(query)) throw new GraphqlException("Truy van GraphQL khong duoc rong.");
            var document = new GraphqlParser(query).Parse();
            if (document.Operation != OperationType.Query) throw new GraphqlException("BookGraphql chi ho tro query.");
            var data = new Dictionary<string, object?>(StringComparer.Ordinal);
            foreach (var field in document.Fields)
            {
                data[field.ResponseName] = field.Name switch
                {
                    "books" => ResolveBooks(field, variables),
                    "book" => ResolveBook(field, variables),
                    _ => throw new GraphqlException($"Truong goc khong ton tai: {field.Name}.")
                };
            }
            return GraphqlResponse.Success(data);
        }
        catch (GraphqlException exception) { return GraphqlResponse.Failure(exception.Message); }
    }

    private List<Dictionary<string, object?>> ResolveBooks(SelectionField field, IReadOnlyDictionary<string, JsonElement>? variables)
    {
        EnsureSelection(field, "books");
        EnsureArguments(field, "genre");
        var genre = field.Arguments.TryGetValue("genre", out var value) ? ResolveValue(value, variables).AsString() : null;
        var books = string.IsNullOrWhiteSpace(genre) ? _store.Books : _store.Books.Where(book => string.Equals(book.Genre, genre, StringComparison.OrdinalIgnoreCase)).ToList();
        return books.Select(book => ShapeBook(book, field.Selection!)).ToList();
    }

    private Dictionary<string, object?>? ResolveBook(SelectionField field, IReadOnlyDictionary<string, JsonElement>? variables)
    {
        EnsureSelection(field, "book");
        EnsureArguments(field, "id");
        if (!field.Arguments.TryGetValue("id", out var value)) throw new GraphqlException("Thieu tham so bat buoc: id.");
        var id = ResolveValue(value, variables).AsString();
        var book = _store.Books.FirstOrDefault(item => item.Id == id);
        return book is null ? null : ShapeBook(book, field.Selection!);
    }

    private static Dictionary<string, object?> ShapeBook(Book book, IReadOnlyList<SelectionField> fields)
    {
        foreach (var field in fields)
            if (!SupportedFields.Contains(field.Name)) throw new GraphqlException($"Truong khong ho tro tren Book: {field.Name}.");
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var field in fields)
            result[field.ResponseName] = field.Name switch
            {
                "id" => book.Id, "title" => book.Title, "author" => book.Author, "year" => book.Year, "genre" => book.Genre, _ => null
            };
        return result;
    }

    private static void EnsureSelection(SelectionField field, string name)
    {
        if (field.Selection is null or { Count: 0 }) throw new GraphqlException($"Truong {name} can co selection.");
    }

    private static void EnsureArguments(SelectionField field, params string[] supported)
    {
        var unsupported = field.Arguments.Keys.Where(name => !supported.Contains(name)).ToArray();
        if (unsupported.Length > 0) throw new GraphqlException($"Tham so khong ho tro: {string.Join(", ", unsupported)}.");
    }

    private static JsonElement ResolveValue(ValueNode value, IReadOnlyDictionary<string, JsonElement>? variables)
    {
        if (!value.IsVariable) return value.JsonValue;
        if (variables is null || !variables.TryGetValue(value.Text, out var variable)) throw new GraphqlException($"Chua truyen variable: ${value.Text}.");
        return variable;
    }
}

public sealed record GraphqlResponse(
    [property: JsonPropertyName("data")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Dictionary<string, object?>? Data,
    [property: JsonPropertyName("errors")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] List<GraphqlError>? Errors)
{
    public static GraphqlResponse Success(Dictionary<string, object?> data) => new(data, null);
    public static GraphqlResponse Failure(string message) => new(null, [new GraphqlError(message)]);
}

public sealed record GraphqlError([property: JsonPropertyName("message")] string Message);
internal sealed class GraphqlException(string message) : Exception(message);
internal enum OperationType { Query, Mutation }
internal sealed record GraphqlDocument(OperationType Operation, IReadOnlyList<SelectionField> Fields);
internal sealed class SelectionField(string name, string responseName, Dictionary<string, ValueNode> arguments, IReadOnlyList<SelectionField>? selection)
{
    public string Name { get; } = name;
    public string ResponseName { get; } = responseName;
    public Dictionary<string, ValueNode> Arguments { get; } = arguments;
    public IReadOnlyList<SelectionField>? Selection { get; } = selection;
}
internal sealed record ValueNode(string Text, JsonElement JsonValue, bool IsVariable);
internal enum TokenKind { Name, String, Number, Boolean, Dollar, Bang, Colon, LParen, RParen, LBrace, RBrace, LBracket, RBracket, Eof }
internal sealed record Token(TokenKind Kind, string Text, int Position);

internal sealed class GraphqlParser
{
    private readonly IReadOnlyList<Token> _tokens;
    private int _index;
    public GraphqlParser(string source) => _tokens = new GraphqlLexer(source).Tokenize();
    public GraphqlDocument Parse()
    {
        var operation = OperationType.Query;
        if (Peek("query") || Peek("mutation"))
        {
            operation = Consume().Text == "mutation" ? OperationType.Mutation : OperationType.Query;
            if (Current.Kind == TokenKind.Name) Consume();
            if (Current.Kind == TokenKind.LParen) ParseVariableDefinitions();
        }
        var fields = ParseSelectionSet();
        Expect(TokenKind.Eof);
        return new GraphqlDocument(operation, fields);
    }
    private IReadOnlyList<SelectionField> ParseSelectionSet()
    {
        Expect(TokenKind.LBrace); var fields = new List<SelectionField>();
        while (Current.Kind != TokenKind.RBrace)
        {
            if (Current.Kind == TokenKind.Eof) throw Error("Truy van ket thuc dot ngot.");
            fields.Add(ParseField());
        }
        Expect(TokenKind.RBrace); return fields;
    }
    private SelectionField ParseField()
    {
        var firstName = Expect(TokenKind.Name).Text; var responseName = firstName; var name = firstName;
        if (Current.Kind == TokenKind.Colon) { Consume(); name = Expect(TokenKind.Name).Text; }
        var arguments = Current.Kind == TokenKind.LParen ? ParseArguments() : new Dictionary<string, ValueNode>(StringComparer.Ordinal);
        var selection = Current.Kind == TokenKind.LBrace ? ParseSelectionSet() : null;
        return new SelectionField(name, responseName, arguments, selection);
    }
    private Dictionary<string, ValueNode> ParseArguments()
    {
        Expect(TokenKind.LParen); var result = new Dictionary<string, ValueNode>(StringComparer.Ordinal);
        while (Current.Kind != TokenKind.RParen) { var name = Expect(TokenKind.Name).Text; Expect(TokenKind.Colon); result[name] = ParseValue(); }
        Expect(TokenKind.RParen); return result;
    }
    private ValueNode ParseValue()
    {
        if (Current.Kind == TokenKind.Dollar) { Consume(); return new ValueNode(Expect(TokenKind.Name).Text, default, true); }
        var token = Consume();
        var json = token.Kind switch
        {
            TokenKind.String => JsonSerializer.Deserialize<JsonElement>(JsonSerializer.Serialize(token.Text)),
            TokenKind.Number => JsonSerializer.Deserialize<JsonElement>(token.Text),
            TokenKind.Boolean => JsonSerializer.Deserialize<JsonElement>(token.Text),
            _ => throw Error($"Gia tri khong hop le tai vi tri {token.Position}.")
        };
        return new ValueNode(token.Text, json, false);
    }
    private void ParseVariableDefinitions()
    {
        Expect(TokenKind.LParen);
        while (Current.Kind != TokenKind.RParen)
        {
            Expect(TokenKind.Dollar); Expect(TokenKind.Name); Expect(TokenKind.Colon); Expect(TokenKind.Name);
            if (Current.Kind == TokenKind.LBracket) { Consume(); Expect(TokenKind.Name); Expect(TokenKind.RBracket); }
            if (Current.Kind == TokenKind.Bang) Consume();
        }
        Expect(TokenKind.RParen);
    }
    private bool Peek(string value) => Current.Kind == TokenKind.Name && Current.Text == value;
    private Token Current => _tokens[_index];
    private Token Consume() => _tokens[_index++];
    private Token Expect(TokenKind kind) { if (Current.Kind != kind) throw Error($"Ky vong {kind} tai vi tri {Current.Position}, nhan duoc '{Current.Text}'."); return Consume(); }
    private GraphqlException Error(string message) => new($"Loi cu phap: {message}");
}

internal sealed class GraphqlLexer
{
    private readonly string _source; private int _position;
    public GraphqlLexer(string source) => _source = source;
    public IReadOnlyList<Token> Tokenize()
    {
        var tokens = new List<Token>();
        while (_position < _source.Length)
        {
            var character = _source[_position];
            if (char.IsWhiteSpace(character) || character == ',') { _position++; continue; }
            if (character == '#') { while (_position < _source.Length && _source[_position] != '\n') _position++; continue; }
            var start = _position;
            if (char.IsLetter(character) || character == '_')
            {
                _position++; while (_position < _source.Length && (char.IsLetterOrDigit(_source[_position]) || _source[_position] == '_')) _position++;
                var text = _source[start.._position]; tokens.Add(new Token(text is "true" or "false" ? TokenKind.Boolean : TokenKind.Name, text, start)); continue;
            }
            if (character == '"')
            {
                _position++; var escaped = false;
                while (_position < _source.Length) { var current = _source[_position++]; if (current == '"' && !escaped) break; escaped = current == '\\' && !escaped; if (current != '\\') escaped = false; }
                var value = JsonSerializer.Deserialize<string>(_source[start.._position]) ?? throw new GraphqlException("Chuoi khong hop le.");
                tokens.Add(new Token(TokenKind.String, value, start)); continue;
            }
            if (char.IsDigit(character) || character == '-')
            {
                _position++; while (_position < _source.Length && (char.IsDigit(_source[_position]) || _source[_position] == '.')) _position++;
                tokens.Add(new Token(TokenKind.Number, _source[start.._position], start)); continue;
            }
            _position++;
            tokens.Add(character switch
            {
                '$' => new(TokenKind.Dollar, "$", start), '!' => new(TokenKind.Bang, "!", start), ':' => new(TokenKind.Colon, ":", start),
                '(' => new(TokenKind.LParen, "(", start), ')' => new(TokenKind.RParen, ")", start), '{' => new(TokenKind.LBrace, "{", start),
                '}' => new(TokenKind.RBrace, "}", start), '[' => new(TokenKind.LBracket, "[", start), ']' => new(TokenKind.RBracket, "]", start),
                _ => throw new GraphqlException($"Ky tu khong hop le '{character}' tai vi tri {start}.")
            });
        }
        tokens.Add(new Token(TokenKind.Eof, string.Empty, _position)); return tokens;
    }
}

internal static class JsonElementExtensions
{
    public static string AsString(this JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString() ?? string.Empty,
        JsonValueKind.Number => value.GetRawText(),
        _ => throw new GraphqlException("Gia tri phai la String hoac ID.")
    };
}
