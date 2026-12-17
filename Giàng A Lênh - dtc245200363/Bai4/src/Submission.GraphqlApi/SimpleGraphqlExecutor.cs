using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

public sealed class SimpleGraphqlExecutor
{
    private static readonly HashSet<string> AssignmentFields = new(StringComparer.Ordinal)
    {
        "id", "title", "description", "dueDate", "isOpen", "maxPoints", "submissionCount", "submissions"
    };
    private static readonly HashSet<string> SubmissionFields = new(StringComparer.Ordinal)
    {
        "studentCode", "status"
    };
    private readonly IReadOnlyList<Assignment> _assignments;

    public SimpleGraphqlExecutor(IReadOnlyList<Assignment> assignments) => _assignments = assignments;

    public GraphqlResponse Execute(string? query, IReadOnlyDictionary<string, JsonElement>? variables = null)
    {
        if (string.IsNullOrWhiteSpace(query))
            return GraphqlResponse.Fail("Truy van GraphQL khong duoc rong.");

        try
        {
            var fields = new QueryParser(query).Parse();
            var roots = fields.Where(f => f.Name == "assignments").ToArray();
            if (roots.Length == 0)
                return GraphqlResponse.Fail("Truy van can co dang: query { assignments { id title } }.");

            var data = new Dictionary<string, object?>(StringComparer.Ordinal);
            foreach (var root in roots)
            {
                ValidateFields(root.Selection, AssignmentFields, "Assignment");
                var isOpen = ReadBooleanArgument(root.Arguments, "isOpen", variables);
                var filtered = isOpen.HasValue
                    ? _assignments.Where(a => a.IsOpen == isOpen.Value)
                    : _assignments;
                var rows = filtered.Select(a => ShapeAssignment(a, root.Selection, variables)).ToArray();
                var responseName = root.Alias ?? root.Name;
                if (data.TryGetValue(responseName, out var existing) && existing is List<Dictionary<string, object?>> list)
                    list.AddRange(rows);
                else
                    data[responseName] = rows.ToList();
            }
            return GraphqlResponse.Success(data);
        }
        catch (GraphqlException ex)
        {
            return GraphqlResponse.Fail(ex.Message);
        }
    }

    private static Dictionary<string, object?> ShapeAssignment(Assignment a, IReadOnlyList<QueryField> fields,
        IReadOnlyDictionary<string, JsonElement>? variables)
    {
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var f in fields.DistinctBy(f => f.Alias ?? f.Name))
        {
            object? value = f.Name switch
            {
                "id" => a.Id,
                "title" => a.Title,
                "description" => a.Description,
                "dueDate" => a.DueDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                "isOpen" => a.IsOpen,
                "maxPoints" => a.MaxPoints,
                "submissionCount" => a.Submissions.Count,
                "submissions" => ShapeSubmissions(a.Submissions, f.Selection),
                _ => throw UnknownField(f.Name, AssignmentFields)
            };
            result[f.Alias ?? f.Name] = value;
        }
        return result;
    }

    private static List<Dictionary<string, object?>> ShapeSubmissions(IReadOnlyList<Submission> submissions,
        IReadOnlyList<QueryField> fields)
    {
        ValidateFields(fields, SubmissionFields, "Submission");
        return submissions.Select(s => fields.DistinctBy(f => f.Alias ?? f.Name).ToDictionary(
            f => f.Alias ?? f.Name,
            f => f.Name switch
            {
                "studentCode" => (object?)s.StudentCode,
                "status" => s.Status,
                _ => throw UnknownField(f.Name, SubmissionFields)
            }, StringComparer.Ordinal)).ToList();
    }

    private static void ValidateFields(IEnumerable<QueryField> fields, HashSet<string> allowed, string typeName)
    {
        foreach (var field in fields)
        {
            if (!allowed.Contains(field.Name)) throw UnknownField(field.Name, allowed);
            if (field.Name == "submissions" && field.Selection.Count == 0)
                throw new GraphqlException("Truong submissions can co cac truong con.");
            if (field.Name != "submissions" && field.Selection.Count > 0)
                throw new GraphqlException($"Truong {field.Name} cua {typeName} khong nhan tap truong con.");
        }
    }

    private static GraphqlException UnknownField(string name, IEnumerable<string> fields) =>
        new($"Truong khong ho tro: {name}. Truong hop le: {string.Join(", ", fields.Order())}.");

    private static bool? ReadBooleanArgument(Dictionary<string, object?> args, string name,
        IReadOnlyDictionary<string, JsonElement>? variables)
    {
        if (!args.TryGetValue(name, out var value)) return null;
        if (value is Variable variable)
        {
            if (variables is null || !variables.TryGetValue(variable.Name, out var json))
                throw new GraphqlException($"Khong tim thay bien ${variable.Name}.");
            if (json.ValueKind is JsonValueKind.True or JsonValueKind.False) return json.GetBoolean();
        }
        if (value is bool boolean) return boolean;
        throw new GraphqlException($"Tham so {name} phai co kieu Boolean.");
    }
}

public sealed record GraphqlResponse(object? Data, List<string>? Errors)
{
    public static GraphqlResponse Success(object data) => new(data, null);
    public static GraphqlResponse Fail(string error) => new(null, [error]);
}

internal sealed record QueryField(string Name, string? Alias, Dictionary<string, object?> Arguments,
    List<QueryField> Selection);
internal sealed record Variable(string Name);
internal sealed class GraphqlException(string message) : Exception(message);

/// <summary>A small recursive parser for the subset used by this lesson; production APIs should use a GraphQL library.</summary>
internal sealed class QueryParser
{
    private static readonly Regex TokenPattern = new(
        "\\s+|#[^\\r\\n]*|\\.\\.\\.|[_A-Za-z][_0-9A-Za-z]*|[0-9]+|\\\"(?:\\\\.|[^\\\"\\\\])*\\\"|[!$():=@\\[\\]{},]",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private readonly List<string> _tokens;
    private int _position;

    public QueryParser(string source) => _tokens = TokenPattern.Matches(source)
        .Select(m => m.Value).Where(t => !string.IsNullOrWhiteSpace(t) && !t.StartsWith('#')).ToList();

    public List<QueryField> Parse()
    {
        if (Peek("query") || Peek("mutation"))
        {
            _position++;
            if (_position < _tokens.Count && IsName(_tokens[_position])) _position++;
            if (Peek("(")) SkipBalanced("(", ")"); // variable declarations
        }
        Expect("{");
        var fields = ParseSelectionSet();
        if (_position != _tokens.Count) throw new GraphqlException("Co noi dung thua sau truy van.");
        return fields;
    }

    private List<QueryField> ParseSelectionSet()
    {
        var fields = new List<QueryField>();
        while (!Peek("}"))
        {
            if (_position >= _tokens.Count) throw new GraphqlException("Truy van thieu dau }.");
            if (Peek("...")) { _position++; if (_position < _tokens.Count) _position++; continue; }
            fields.Add(ParseField());
        }
        Expect("}");
        return fields;
    }

    private QueryField ParseField()
    {
        var first = ReadName();
        string? alias = null;
        var name = first;
        if (Peek(":")) { _position++; alias = first; name = ReadName(); }
        var arguments = new Dictionary<string, object?>(StringComparer.Ordinal);
        if (Peek("("))
        {
            _position++;
            while (!Peek(")"))
            {
                var argName = ReadName(); Expect(":"); arguments[argName] = ReadValue();
            }
            Expect(")");
        }
        var selection = Peek("{") ? (AdvanceAndParseSelection()) : [];
        return new QueryField(name, alias, arguments, selection);
    }

    private List<QueryField> AdvanceAndParseSelection() { Expect("{"); return ParseSelectionSet(); }

    private object? ReadValue()
    {
        if (_position >= _tokens.Count) throw new GraphqlException("Thieu gia tri tham so.");
        var token = _tokens[_position++];
        if (token == "$") return new Variable(ReadName());
        if (token.StartsWith('"')) return JsonSerializer.Deserialize<string>(token);
        if (token == "true") return true;
        if (token == "false") return false;
        if (int.TryParse(token, out var number)) return number;
        throw new GraphqlException($"Gia tri tham so khong hop le: {token}.");
    }

    private void SkipBalanced(string open, string close)
    {
        Expect(open); var depth = 1;
        while (depth > 0 && _position < _tokens.Count)
        {
            var token = _tokens[_position++]; if (token == open) depth++; else if (token == close) depth--;
        }
        if (depth != 0) throw new GraphqlException("Khai bao bien khong hop le.");
    }

    private string ReadName()
    {
        if (_position >= _tokens.Count || !IsName(_tokens[_position]))
            throw new GraphqlException("Ten truong GraphQL khong hop le.");
        return _tokens[_position++];
    }
    private static bool IsName(string value) => Regex.IsMatch(value, "^[_A-Za-z][_0-9A-Za-z]*$");
    private bool Peek(string? token = null) => _position < _tokens.Count && (token is null || _tokens[_position] == token);
    private void Expect(string token)
    {
        if (!Peek(token)) throw new GraphqlException($"Truy van khong hop le: can '{token}'.");
        _position++;
    }
}
