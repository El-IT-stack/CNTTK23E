using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

sealed class SimpleGraphqlExecutor
{
    public const string Schema = """
        type Query {
          books(genre: String): [Book!]!
          book(id: ID!): Book
          assignments(isOpen: Boolean): [Assignment!]!
          assignment(id: ID!): Assignment
        }
        type Mutation {
          addBook(title: String!, author: String!, year: Int!, genre: String!): Book!
          submitAssignment(assignmentId: ID!, studentCode: String!): Submission!
        }
        type Book { id: ID!, title: String!, author: String!, year: Int!, genre: String!, maxPoints: Int! }
        type Assignment {
          id: ID!, title: String!, description: String!, dueDate: String!, isOpen: Boolean!
          maxPoints: Int!, submissionCount: Int!, gradedRate: Float!, submissions: [Submission!]!
          lateStudents: [Student!]!
        }
        type Submission { id: ID!, studentCode: String!, status: String!, score: Int, submittedAt: String! }
        type Student { studentCode: String! }
        """;

    private readonly List<Book> _books =
    [
        new(1, "C# in Depth", "Jon Skeet", 2019, "Programming", 500),
        new(2, "Designing Data-Intensive Applications", "Martin Kleppmann", 2017, "Architecture", 450),
        new(3, "Clean Code", "Robert C. Martin", 2008, "Programming", 400),
        new(4, "The Pragmatic Programmer", "David Thomas and Andrew Hunt", 2019, "Web", 350),
        new(5, "Building Microservices", "Sam Newman", 2021, "Architecture", 300)
    ];

    public List<Assignment> Assignments { get; } =
    [
        new(1, "Bai tap REST API", "Xay dung REST API voi ASP.NET Core", new(2026, 3, 15), true, 10,
            [new(1, "SV001", "graded", 9, new(2026, 3, 10)), new(2, "SV002", "received", null, new(2026, 3, 14))]),
        new(2, "Bai tap SignalR", "Trao doi du lieu thoi gian thuc", new(2026, 4, 15), true, 10,
            [new(3, "SV001", "processing", null, new(2026, 4, 10))]),
        new(3, "Bai tap GraphQL", "Truy van du lieu voi GraphQL", new(2026, 5, 15), false, 20, [])
    ];

    public GraphqlResponse Execute(string? query, JsonElement? variables)
    {
        if (string.IsNullOrWhiteSpace(query))
            return GraphqlResponse.Error("Truy van GraphQL khong duoc rong.");

        try
        {
            var operation = new QueryParser(query).Parse();
            var data = new Dictionary<string, object?>();
            foreach (var field in operation.Fields)
            {
                var root = ResolveRoot(field, operation.IsMutation, variables);
                data[field.ResponseName] = Shape(root.Value, root.TypeName, field.Children, variables);
            }
            return GraphqlResponse.Success(data);
        }
        catch (GraphqlException exception)
        {
            return GraphqlResponse.Error(exception.Message);
        }
        catch (FormatException)
        {
            return GraphqlResponse.Error("Gia tri argument khong hop le.");
        }
    }

    private (object? Value, string TypeName) ResolveRoot(Field field, bool mutation, JsonElement? variables)
    {
        var args = ResolveArguments(field.Arguments, variables);
        if (mutation)
        {
            return field.Name switch
            {
                "addBook" => (AddBook(args), "Book"),
                "submitAssignment" => (Submit(args), "Submission"),
                _ => throw new GraphqlException($"Truong mutation khong ho tro: {field.Name}.")
            };
        }

        return field.Name switch
        {
            "books" => (_books.Where(book => !args.TryGetValue("genre", out var genre) ||
                string.Equals(book.Genre, genre?.ToString(), StringComparison.Ordinal)).ToList(), "Book"),
            "book" => (_books.FirstOrDefault(book => book.Id == RequiredInt(args, "id")), "Book"),
            "assignments" => (FilterAssignments(args), "Assignment"),
            "assignment" => (Assignments.FirstOrDefault(item => item.Id == RequiredInt(args, "id")), "Assignment"),
            _ => throw new GraphqlException($"Truong query khong ho tro: {field.Name}.")
        };
    }

    private List<Assignment> FilterAssignments(Dictionary<string, object?> args)
    {
        if (args.TryGetValue("isOpen", out var isOpen) && isOpen is bool open)
            return Assignments.Where(item => item.IsOpen == open).ToList();
        return Assignments;
    }

    private object AddBook(Dictionary<string, object?> args)
    {
        var book = new Book(_books.Max(book => book.Id) + 1,
            RequiredString(args, "title"), RequiredString(args, "author"), RequiredInt(args, "year"),
            RequiredString(args, "genre"), 0);
        _books.Add(book);
        return book;
    }

    private object Submit(Dictionary<string, object?> args)
    {
        var assignment = Assignments.FirstOrDefault(item => item.Id == RequiredInt(args, "assignmentId"))
            ?? throw new GraphqlException("Khong tim thay bai tap.");
        if (!assignment.IsOpen)
            throw new GraphqlException($"Bai tap {assignment.Id} da dong.");
        var studentCode = RequiredString(args, "studentCode");
        var submission = new Submission(Assignments.SelectMany(item => item.Submissions).Select(item => item.Id).DefaultIfEmpty().Max() + 1,
            studentCode, "received", null, DateOnly.FromDateTime(DateTime.UtcNow));
        assignment.Submissions.Add(submission);
        return submission;
    }

    private static object? Shape(object? value, string typeName, IReadOnlyList<Field> fields, JsonElement? variables)
    {
        if (value is null) return null;
        if (typeName == "Scalar")
        {
            if (fields.Count > 0) throw new GraphqlException("Truong scalar khong nhan selection set.");
            return value;
        }
        if (value is System.Collections.IEnumerable sequence and not string)
        {
            var list = new List<object?>();
            foreach (var item in sequence) list.Add(Shape(item, typeName, fields, variables));
            return list;
        }
        if (fields.Count == 0) throw new GraphqlException($"Truong kieu {typeName} can co selection set.");

        var shaped = new Dictionary<string, object?>();
        foreach (var field in fields)
        {
            var child = ResolveChild(value, typeName, field);
            shaped[field.ResponseName] = Shape(child.Value, child.TypeName, field.Children, variables);
        }
        return shaped;
    }

    private static (object? Value, string TypeName) ResolveChild(object source, string typeName, Field field)
    {
        if (typeName == "Book" && source is Book book)
        {
            return field.Name switch
            {
                "id" => (book.Id, "Scalar"), "title" => (book.Title, "Scalar"),
                "author" => (book.Author, "Scalar"), "year" => (book.Year, "Scalar"),
                "genre" => (book.Genre, "Scalar"), "maxPoints" => (book.MaxPoints, "Scalar"),
                _ => throw UnknownField(typeName, field.Name)
            };
        }
        if (typeName == "Assignment" && source is Assignment assignment)
        {
            return field.Name switch
            {
                "id" => (assignment.Id, "Scalar"), "title" => (assignment.Title, "Scalar"),
                "description" => (assignment.Description, "Scalar"),
                "dueDate" => (assignment.DueDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), "Scalar"),
                "isOpen" => (assignment.IsOpen, "Scalar"), "maxPoints" => (assignment.MaxPoints, "Scalar"),
                "submissionCount" => (assignment.Submissions.Count, "Scalar"),
                "gradedRate" => (assignment.Submissions.Count == 0 ? 0d :
                    (double)assignment.Submissions.Count(item => item.Score.HasValue) / assignment.Submissions.Count, "Scalar"),
                "submissions" => (assignment.Submissions, "Submission"),
                "lateStudents" => (assignment.Submissions.Where(item => item.SubmittedAt > assignment.DueDate)
                    .Select(item => new Student(item.StudentCode)).DistinctBy(item => item.StudentCode).ToList(), "Student"),
                _ => throw UnknownField(typeName, field.Name)
            };
        }
        if (typeName == "Submission" && source is Submission submission)
        {
            return field.Name switch
            {
                "id" => (submission.Id, "Scalar"), "studentCode" => (submission.StudentCode, "Scalar"),
                "status" => (submission.Status, "Scalar"), "score" => (submission.Score, "Scalar"),
                "submittedAt" => (submission.SubmittedAt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), "Scalar"),
                _ => throw UnknownField(typeName, field.Name)
            };
        }
        if (typeName == "Student" && source is Student student && field.Name == "studentCode")
            return (student.StudentCode, "Scalar");
        throw UnknownField(typeName, field.Name);
    }

    private static GraphqlException UnknownField(string type, string field) =>
        new($"Truong khong ho tro: {field}.");

    private static Dictionary<string, object?> ResolveArguments(Dictionary<string, ValueNode> args, JsonElement? variables)
    {
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var (key, value) in args)
        {
            if (value.VariableName is { } variable)
            {
                if (variables is not { ValueKind: JsonValueKind.Object } json || !json.TryGetProperty(variable, out var property))
                    throw new GraphqlException($"Khong co variable ${variable}.");
                result[key] = property.ValueKind switch
                {
                    JsonValueKind.String => property.GetString(),
                    JsonValueKind.Number => property.GetInt32(),
                    JsonValueKind.True => true,
                    JsonValueKind.False => false,
                    JsonValueKind.Null => null,
                    _ => property.GetRawText()
                };
            }
            else result[key] = value.Literal;
        }
        return result;
    }

    private static int RequiredInt(Dictionary<string, object?> args, string name) =>
        args.TryGetValue(name, out var value) ? Convert.ToInt32(value, CultureInfo.InvariantCulture) :
            throw new GraphqlException($"Thieu argument '{name}'.");
    private static string RequiredString(Dictionary<string, object?> args, string name) =>
        args.TryGetValue(name, out var value) && value is string text ? text :
            throw new GraphqlException($"Thieu hoac sai argument '{name}'.");
}

record Book(int Id, string Title, string Author, int Year, string Genre, int MaxPoints);
record Student(string StudentCode);
record Submission(int Id, string StudentCode, string Status, int? Score, DateOnly SubmittedAt);
record Assignment(int Id, string Title, string Description, DateOnly DueDate, bool IsOpen, int MaxPoints, List<Submission> Submissions);
record GraphqlResponse(Dictionary<string, object?>? Data, string[]? Errors)
{
    public static GraphqlResponse Success(Dictionary<string, object?> data) => new(data, null);
    public static GraphqlResponse Error(string message) => new(null, [message]);
}

sealed class QueryParser
{
    private readonly List<string> _tokens;
    private int _index;
    public QueryParser(string query) => _tokens = Tokenize(query);

    public Operation Parse()
    {
        var mutation = false;
        if (Peek("query") || Peek("mutation"))
        {
            mutation = Take() == "mutation";
            if (Current is { } name && Regex.IsMatch(name, @"^[_A-Za-z][_0-9A-Za-z]*$") && !Peek("{")) Take();
            if (Peek("(")) SkipBalanced("(", ")");
        }
        var fields = ParseSet();
        if (_index != _tokens.Count) throw new GraphqlException("Truy van GraphQL sai cu phap.");
        return new Operation(mutation, fields);
    }

    private List<Field> ParseSet()
    {
        Expect("{");
        var fields = new List<Field>();
        while (Current is not null && !Peek("}"))
        {
            var first = Take();
            if (!IsName(first)) throw new GraphqlException("Truy van GraphQL sai cu phap.");
            var name = first;
            var alias = first;
            if (Peek(":")) { Take(); alias = name; name = Take(); }
            var arguments = new Dictionary<string, ValueNode>(StringComparer.Ordinal);
            if (Peek("("))
            {
                Take();
                while (Current is not null && !Peek(")"))
                {
                    var key = Take(); Expect(":");
                    var raw = Take();
                    if (raw == "$") arguments[key] = new ValueNode(null, Take());
                    else if (raw.StartsWith('"')) arguments[key] = new ValueNode(JsonSerializer.Deserialize<string>(raw), null);
                    else if (int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var integer)) arguments[key] = new ValueNode(integer, null);
                    else if (raw == "true" || raw == "false") arguments[key] = new ValueNode(raw == "true", null);
                    else arguments[key] = new ValueNode(raw, null);
                    if (Peek(",")) Take();
                }
                Expect(")");
            }
            var children = Peek("{") ? ParseSet() : [];
            fields.Add(new Field(name, alias, arguments, children));
        }
        Expect("}");
        return fields;
    }

    private void SkipBalanced(string open, string close)
    {
        Expect(open); var depth = 1;
        while (depth > 0 && Current is not null)
        {
            var token = Take(); if (token == open) depth++; if (token == close) depth--;
        }
        if (depth != 0) throw new GraphqlException("Truy van GraphQL sai cu phap.");
    }
    private static List<string> Tokenize(string query)
    {
        var tokens = new List<string>();
        for (var i = 0; i < query.Length;)
        {
            if (char.IsWhiteSpace(query[i]) || query[i] == ',') { i++; continue; }
            if (query[i] == '#') { while (i < query.Length && query[i] != '\n') i++; continue; }
            if (query[i] == '"')
            {
                var start = i++;
                while (i < query.Length) { if (query[i++] == '"' && query[i - 2] != '\\') break; }
                if (query[i - 1] != '"') throw new GraphqlException("Truy van GraphQL sai cu phap.");
                tokens.Add(query[start..i]); continue;
            }
            if ("{}():![]$".Contains(query[i])) { tokens.Add(query[i++].ToString()); continue; }
            if (char.IsLetterOrDigit(query[i]) || query[i] is '_' or '-')
            {
                var start = i++; while (i < query.Length && (char.IsLetterOrDigit(query[i]) || query[i] is '_' or '.' or '-')) i++;
                tokens.Add(query[start..i]); continue;
            }
            throw new GraphqlException("Truy van GraphQL sai cu phap.");
        }
        return tokens;
    }
    private bool Peek(string value) => Current == value;
    private string? Current => _index < _tokens.Count ? _tokens[_index] : null;
    private string Take() => _index < _tokens.Count ? _tokens[_index++] : throw new GraphqlException("Truy van GraphQL sai cu phap.");
    private void Expect(string value) { if (!Peek(value)) throw new GraphqlException("Truy van GraphQL sai cu phap."); Take(); }
    private static bool IsName(string value) => Regex.IsMatch(value, @"^[_A-Za-z][_0-9A-Za-z]*$");
}

record Operation(bool IsMutation, List<Field> Fields);
record Field(string Name, string ResponseName, Dictionary<string, ValueNode> Arguments, List<Field> Children);
record ValueNode(object? Literal, string? VariableName);
sealed class GraphqlException(string message) : Exception(message);
