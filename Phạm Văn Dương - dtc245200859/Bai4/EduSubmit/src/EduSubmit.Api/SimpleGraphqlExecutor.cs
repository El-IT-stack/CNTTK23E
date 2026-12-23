using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

public sealed class SimpleGraphqlExecutor
{
    private static readonly HashSet<string> AssignmentFields =
        ["id", "title", "description", "dueDate", "isOpen", "submissionCount", "submissions"];

    private static readonly HashSet<string> SubmissionFields = ["studentCode", "status"];

    private readonly EduStore _store;

    public SimpleGraphqlExecutor(EduStore store) => _store = store;

    public GraphqlResponse Execute(string? query, IReadOnlyDictionary<string, JsonElement>? variables)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(query))
                throw new GraphqlException("Truy van GraphQL khong duoc rong.");

            var document = new GraphqlParser(query).Parse();
            var data = document.Operation == OperationType.Mutation
                ? ExecuteMutation(document.Fields, variables)
                : ExecuteQuery(document.Fields, variables);

            return GraphqlResponse.Success(data);
        }
        catch (GraphqlException exception)
        {
            return GraphqlResponse.Failure(exception.Message);
        }
        catch (Exception exception)
        {
            return GraphqlResponse.Failure($"Loi xu ly GraphQL: {exception.Message}");
        }
    }

    private Dictionary<string, object?> ExecuteQuery(
        IReadOnlyList<SelectionField> fields,
        IReadOnlyDictionary<string, JsonElement>? variables)
    {
        var data = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var field in fields)
        {
            data[field.ResponseName] = field.Name switch
            {
                "assignments" => ResolveAssignments(field, variables),
                "assignment" => ResolveAssignment(field, variables),
                _ => throw new GraphqlException($"Truong goc khong ton tai: {field.Name}.")
            };
        }

        return data;
    }

    private Dictionary<string, object?> ExecuteMutation(
        IReadOnlyList<SelectionField> fields,
        IReadOnlyDictionary<string, JsonElement>? variables)
    {
        var data = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var field in fields)
        {
            if (field.Name != "submitAssignment")
                throw new GraphqlException($"Mutation khong ho tro: {field.Name}.");

            var assignmentId = GetIntArgument(field, "assignmentId", variables, required: true);
            var studentCode = GetStringArgument(field, "studentCode", variables, required: true);
            var assignment = _store.Assignments.FirstOrDefault(item => item.Id == assignmentId)
                ?? throw new GraphqlException($"Khong tim thay bai tap co id = {assignmentId}.");

            if (!assignment.IsOpen)
                throw new GraphqlException($"Bai tap {assignmentId} da dong, khong nhan bai nop.");

            var submission = new Submission(studentCode, "received");
            assignment.Submissions.Add(submission);
            data[field.ResponseName] = ShapeSubmission(submission, field.Selection);
        }

        return data;
    }

    private List<Dictionary<string, object?>> ResolveAssignments(
        SelectionField field,
        IReadOnlyDictionary<string, JsonElement>? variables)
    {
        EnsureSelection(field, "assignments");
        EnsureArguments(field, ["isOpen"]);
        var isOpen = GetOptionalBoolArgument(field, "isOpen", variables);
        var assignments = isOpen is null
            ? _store.Assignments
            : _store.Assignments.Where(assignment => assignment.IsOpen == isOpen.Value).ToList();

        return assignments.Select(assignment => ShapeAssignment(assignment, field.Selection!)).ToList();
    }

    private Dictionary<string, object?>? ResolveAssignment(
        SelectionField field,
        IReadOnlyDictionary<string, JsonElement>? variables)
    {
        EnsureSelection(field, "assignment");
        EnsureArguments(field, ["id"]);
        var id = GetIntArgument(field, "id", variables, required: true);
        var assignment = _store.Assignments.FirstOrDefault(item => item.Id == id);
        return assignment is null ? null : ShapeAssignment(assignment, field.Selection!);
    }

    private static Dictionary<string, object?> ShapeAssignment(
        Assignment assignment,
        IReadOnlyList<SelectionField> fields)
    {
        ValidateFields(fields, AssignmentFields, "Assignment");
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var field in fields)
        {
            result[field.ResponseName] = field.Name switch
            {
                "id" => assignment.Id,
                "title" => assignment.Title,
                "description" => assignment.Description,
                "dueDate" => assignment.DueDate,
                "isOpen" => assignment.IsOpen,
                "submissionCount" => assignment.Submissions.Count,
                "submissions" => ShapeSubmissions(assignment.Submissions, field.Selection),
                _ => null
            };
        }

        return result;
    }

    private static List<Dictionary<string, object?>> ShapeSubmissions(
        IEnumerable<Submission> submissions,
        IReadOnlyList<SelectionField>? fields)
    {
        if (fields is null or { Count: 0 })
            throw new GraphqlException("Truong submissions can co selection.");

        ValidateFields(fields, SubmissionFields, "Submission");
        return submissions.Select(submission => ShapeSubmission(submission, fields)).ToList();
    }

    private static Dictionary<string, object?> ShapeSubmission(
        Submission submission,
        IReadOnlyList<SelectionField>? fields)
    {
        if (fields is null or { Count: 0 })
            throw new GraphqlException("Mutation submitAssignment can co selection.");

        ValidateFields(fields, SubmissionFields, "Submission");
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var field in fields)
        {
            result[field.ResponseName] = field.Name switch
            {
                "studentCode" => submission.StudentCode,
                "status" => submission.Status,
                _ => null
            };
        }

        return result;
    }

    private static void ValidateFields(
        IReadOnlyList<SelectionField> fields,
        IReadOnlySet<string> supported,
        string typeName)
    {
        foreach (var field in fields)
        {
            if (!supported.Contains(field.Name))
                throw new GraphqlException($"Truong khong ho tro tren {typeName}: {field.Name}.");
        }
    }

    private static void EnsureSelection(SelectionField field, string fieldName)
    {
        if (field.Selection is null or { Count: 0 })
            throw new GraphqlException($"Truong {fieldName} can co selection.");
    }

    private static void EnsureArguments(SelectionField field, params string[] supported)
    {
        var unsupported = field.Arguments.Keys.Where(name => !supported.Contains(name)).ToArray();
        if (unsupported.Length > 0)
            throw new GraphqlException($"Tham so khong ho tro: {string.Join(", ", unsupported)}.");
    }

    private static bool? GetOptionalBoolArgument(
        SelectionField field,
        string name,
        IReadOnlyDictionary<string, JsonElement>? variables)
    {
        if (!field.Arguments.TryGetValue(name, out var value)) return null;
        var resolved = ResolveValue(value, variables);
        return resolved.ValueKind == JsonValueKind.True || resolved.ValueKind == JsonValueKind.False
            ? resolved.GetBoolean()
            : throw new GraphqlException($"Tham so {name} phai la Boolean.");
    }

    private static string GetStringArgument(
        SelectionField field,
        string name,
        IReadOnlyDictionary<string, JsonElement>? variables,
        bool required)
    {
        if (!field.Arguments.TryGetValue(name, out var value))
        {
            if (required) throw new GraphqlException($"Thieu tham so bat buoc: {name}.");
            return string.Empty;
        }

        var result = ResolveValue(value, variables).GetStringValue();
        if (string.IsNullOrWhiteSpace(result) && required)
            throw new GraphqlException($"Tham so {name} khong duoc rong.");
        return result;
    }

    private static int GetIntArgument(
        SelectionField field,
        string name,
        IReadOnlyDictionary<string, JsonElement>? variables,
        bool required)
    {
        if (!field.Arguments.TryGetValue(name, out var value))
        {
            if (required) throw new GraphqlException($"Thieu tham so bat buoc: {name}.");
            return 0;
        }

        var resolved = ResolveValue(value, variables);
        if (resolved.ValueKind == JsonValueKind.Number && resolved.TryGetInt32(out var number)) return number;
        if (resolved.ValueKind == JsonValueKind.String && int.TryParse(resolved.GetString(), out number)) return number;
        throw new GraphqlException($"Tham so {name} phai la ID so.");
    }

    private static JsonElement ResolveValue(
        ValueNode value,
        IReadOnlyDictionary<string, JsonElement>? variables)
    {
        if (!value.IsVariable)
            return value.JsonValue;

        if (variables is null || !variables.TryGetValue(value.Text, out var variable))
            throw new GraphqlException($"Chua truyen variable: ${value.Text}.");
        return variable;
    }
}

public sealed record GraphqlResponse(
    [property: JsonPropertyName("data")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    Dictionary<string, object?>? Data,
    [property: JsonPropertyName("errors")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    List<GraphqlError>? Errors)
{
    public static GraphqlResponse Success(Dictionary<string, object?> data) => new(data, null);
    public static GraphqlResponse Failure(string message) => new(null, [new GraphqlError(message)]);
}

public sealed record GraphqlError([property: JsonPropertyName("message")] string Message);

internal sealed class GraphqlException(string message) : Exception(message);

internal enum OperationType
{
    Query,
    Mutation
}

internal sealed record GraphqlDocument(OperationType Operation, IReadOnlyList<SelectionField> Fields);

internal sealed class SelectionField(
    string name,
    string responseName,
    Dictionary<string, ValueNode> arguments,
    IReadOnlyList<SelectionField>? selection)
{
    public string Name { get; } = name;
    public string ResponseName { get; } = responseName;
    public Dictionary<string, ValueNode> Arguments { get; } = arguments;
    public IReadOnlyList<SelectionField>? Selection { get; } = selection;
}

internal sealed record ValueNode(string Text, JsonElement JsonValue, bool IsVariable);

internal enum TokenKind
{
    Name,
    String,
    Number,
    Boolean,
    Dollar,
    Bang,
    Colon,
    LParen,
    RParen,
    LBrace,
    RBrace,
    LBracket,
    RBracket,
    Eof
}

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
        Expect(TokenKind.LBrace);
        var fields = new List<SelectionField>();
        while (Current.Kind != TokenKind.RBrace)
        {
            if (Current.Kind == TokenKind.Eof)
                throw Error("Truy van ket thuc dot ngot.");
            fields.Add(ParseField());
        }

        Expect(TokenKind.RBrace);
        return fields;
    }

    private SelectionField ParseField()
    {
        var firstName = Expect(TokenKind.Name).Text;
        var responseName = firstName;
        var name = firstName;
        if (Current.Kind == TokenKind.Colon)
        {
            Consume();
            name = Expect(TokenKind.Name).Text;
        }

        var arguments = Current.Kind == TokenKind.LParen
            ? ParseArguments()
            : new Dictionary<string, ValueNode>(StringComparer.Ordinal);
        IReadOnlyList<SelectionField>? selection = Current.Kind == TokenKind.LBrace ? ParseSelectionSet() : null;
        return new SelectionField(name, responseName, arguments, selection);
    }

    private Dictionary<string, ValueNode> ParseArguments()
    {
        Expect(TokenKind.LParen);
        var arguments = new Dictionary<string, ValueNode>(StringComparer.Ordinal);
        while (Current.Kind != TokenKind.RParen)
        {
            var name = Expect(TokenKind.Name).Text;
            Expect(TokenKind.Colon);
            arguments[name] = ParseValue();
        }

        Expect(TokenKind.RParen);
        return arguments;
    }

    private ValueNode ParseValue()
    {
        if (Current.Kind == TokenKind.Dollar)
        {
            Consume();
            return new ValueNode(Expect(TokenKind.Name).Text, default, true);
        }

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
            Expect(TokenKind.Dollar);
            Expect(TokenKind.Name);
            Expect(TokenKind.Colon);
            Expect(TokenKind.Name);
            if (Current.Kind == TokenKind.LBracket)
            {
                Consume();
                Expect(TokenKind.Name);
                Expect(TokenKind.RBracket);
            }
            if (Current.Kind == TokenKind.Bang) Consume();
        }

        Expect(TokenKind.RParen);
    }

    private bool Peek(string value) => Current.Kind == TokenKind.Name && Current.Text == value;

    private Token Current => _tokens[_index];

    private Token Consume() => _tokens[_index++];

    private Token Expect(TokenKind kind)
    {
        if (Current.Kind != kind)
            throw Error($"Ky vong {kind} tai vi tri {Current.Position}, nhan duoc '{Current.Text}'.");
        return Consume();
    }

    private GraphqlException Error(string message) => new($"Loi cu phap: {message}");
}

internal sealed class GraphqlLexer
{
    private readonly string _source;
    private int _position;

    public GraphqlLexer(string source) => _source = source;

    public IReadOnlyList<Token> Tokenize()
    {
        var tokens = new List<Token>();
        while (_position < _source.Length)
        {
            var character = _source[_position];
            if (char.IsWhiteSpace(character) || character == ',')
            {
                _position++;
                continue;
            }

            if (character == '#')
            {
                while (_position < _source.Length && _source[_position] != '\n') _position++;
                continue;
            }

            var start = _position;
            if (char.IsLetter(character) || character == '_')
            {
                _position++;
                while (_position < _source.Length && (char.IsLetterOrDigit(_source[_position]) || _source[_position] == '_'))
                    _position++;
                var text = _source[start.._position];
                var kind = text is "true" or "false" ? TokenKind.Boolean : TokenKind.Name;
                tokens.Add(new Token(kind, text, start));
                continue;
            }

            if (character == '"')
            {
                _position++;
                var escaped = false;
                while (_position < _source.Length)
                {
                    var current = _source[_position++];
                    if (current == '"' && !escaped) break;
                    escaped = current == '\\' && !escaped;
                    if (current != '\\') escaped = false;
                }

                var raw = _source[start.._position];
                var value = JsonSerializer.Deserialize<string>(raw)
                    ?? throw new GraphqlException($"Chuoi khong hop le tai vi tri {start}.");
                tokens.Add(new Token(TokenKind.String, value, start));
                continue;
            }

            if (char.IsDigit(character) || character == '-')
            {
                _position++;
                while (_position < _source.Length && (char.IsDigit(_source[_position]) || _source[_position] == '.')) _position++;
                tokens.Add(new Token(TokenKind.Number, _source[start.._position], start));
                continue;
            }

            _position++;
            tokens.Add(character switch
            {
                '$' => new Token(TokenKind.Dollar, "$", start),
                '!' => new Token(TokenKind.Bang, "!", start),
                ':' => new Token(TokenKind.Colon, ":", start),
                '(' => new Token(TokenKind.LParen, "(", start),
                ')' => new Token(TokenKind.RParen, ")", start),
                '{' => new Token(TokenKind.LBrace, "{", start),
                '}' => new Token(TokenKind.RBrace, "}", start),
                '[' => new Token(TokenKind.LBracket, "[", start),
                ']' => new Token(TokenKind.RBracket, "]", start),
                _ => throw new GraphqlException($"Ky tu khong hop le '{character}' tai vi tri {start}.")
            });
        }

        tokens.Add(new Token(TokenKind.Eof, string.Empty, _position));
        return tokens;
    }
}

internal static class JsonElementExtensions
{
    public static string GetStringValue(this JsonElement value)
    {
        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString() ?? string.Empty,
            JsonValueKind.Number => value.GetRawText(),
            _ => throw new GraphqlException("Gia tri phai la String hoac ID.")
        };
    }
}
