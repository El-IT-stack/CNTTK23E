internal sealed class SimpleGraphqlExecutor(
    IReadOnlyList<Assignment> assignments,
    IReadOnlyList<Submission> submissions)
{
    public Dictionary<string, object?> Execute(string query)
    {
        var fields = new SimpleGraphqlParser(query).Parse();
        var data = new Dictionary<string, object?>();

        foreach (var field in fields)
        {
            if (data.ContainsKey(field.Name))
                throw new GraphqlRequestException($"Field '{field.Name}' is selected more than once.");

            data[field.Name] = field.Name switch
            {
                "assignments" => ResolveAssignments(field),
                "assignment" => ResolveAssignment(field),
                _ => throw new GraphqlRequestException($"Unknown root field '{field.Name}'.")
            };
        }

        return data;
    }

    private object ResolveAssignments(GraphqlField field)
    {
        if (field.Arguments.Count > 0)
            throw new GraphqlRequestException("Field 'assignments' does not accept arguments.");

        RequireSelection(field);
        ValidateAssignmentFields(field.Selection);
        return assignments.Select(assignment => ProjectAssignment(assignment, field.Selection)).ToArray();
    }

    private object? ResolveAssignment(GraphqlField field)
    {
        if (!field.Arguments.TryGetValue("id", out var id))
            throw new GraphqlRequestException("Field 'assignment' requires an integer 'id' argument.");
        if (field.Arguments.Count != 1)
            throw new GraphqlRequestException("Field 'assignment' only accepts the 'id' argument.");

        RequireSelection(field);
        ValidateAssignmentFields(field.Selection);
        var assignment = assignments.FirstOrDefault(item => item.Id == id);
        return assignment is null ? null : ProjectAssignment(assignment, field.Selection);
    }

    private Dictionary<string, object?> ProjectAssignment(Assignment assignment, IReadOnlyList<GraphqlField> selection)
    {
        var result = new Dictionary<string, object?>();

        foreach (var field in selection)
        {
            if (field.Name == "submissions")
            {
                RequireSelection(field);
                ValidateSubmissionFields(field.Selection);
                result[field.Name] = submissions
                    .Where(item => item.AssignmentId == assignment.Id)
                    .Select(item => ProjectSubmission(item, field.Selection))
                    .ToArray();
                continue;
            }

            if (field.Selection.Count > 0)
                throw new GraphqlRequestException($"Scalar field '{field.Name}' cannot have a selection set.");

            result[field.Name] = field.Name switch
            {
                "id" => assignment.Id,
                "title" => assignment.Title,
                "description" => assignment.Description,
                "dueDate" => assignment.DueDate,
                "isOpen" => assignment.IsOpen,
                "maxPoints" => assignment.MaxPoints,
                "submissionCount" => submissions.Count(item => item.AssignmentId == assignment.Id),
                _ => throw new GraphqlRequestException($"Unknown assignment field '{field.Name}'.")
            };
        }

        return result;
    }

    private static Dictionary<string, object?> ProjectSubmission(
        Submission submission,
        IReadOnlyList<GraphqlField> selection)
    {
        var result = new Dictionary<string, object?>();
        foreach (var field in selection)
        {
            if (field.Arguments.Count > 0 || field.Selection.Count > 0)
                throw new GraphqlRequestException($"Submission field '{field.Name}' is a scalar and takes no arguments.");

            result[field.Name] = field.Name switch
            {
                "id" => submission.Id,
                "studentCode" => submission.StudentCode,
                "submittedAt" => submission.SubmittedAt,
                "status" => submission.Status,
                _ => throw new GraphqlRequestException($"Unknown submission field '{field.Name}'.")
            };
        }

        return result;
    }

    private static void ValidateAssignmentFields(IReadOnlyList<GraphqlField> fields)
    {
        if (fields.Count == 0)
            throw new GraphqlRequestException("An assignment selection set must contain at least one field.");
        foreach (var field in fields)
        {
            if (field.Name != "submissions" && field.Arguments.Count > 0)
                throw new GraphqlRequestException($"Assignment field '{field.Name}' does not accept arguments.");
            if (field.Name == "submissions" && field.Arguments.Count > 0)
                throw new GraphqlRequestException("Field 'submissions' does not accept arguments.");
        }
    }

    private static void ValidateSubmissionFields(IReadOnlyList<GraphqlField> fields)
    {
        if (fields.Count == 0)
            throw new GraphqlRequestException("A submission selection set must contain at least one field.");
    }

    private static void RequireSelection(GraphqlField field)
    {
        if (field.Selection.Count == 0)
            throw new GraphqlRequestException($"Object field '{field.Name}' requires a selection set.");
    }
}

internal sealed class SimpleGraphqlParser(string query)
{
    private readonly List<string> _tokens = Tokenize(query);
    private int _position;

    public IReadOnlyList<GraphqlField> Parse()
    {
        if (Match("query"))
        {
            if (!PeekIs("{"))
                ReadIdentifier();
        }
        else if (PeekIs("mutation") || PeekIs("subscription"))
        {
            throw new GraphqlRequestException("Only query operations are supported.");
        }

        var fields = ParseSelectionSet();
        if (_position != _tokens.Count)
            throw new GraphqlRequestException($"Unexpected token '{Current()}'.");
        if (fields.Count == 0)
            throw new GraphqlRequestException("The query must select at least one field.");
        return fields;
    }

    private List<GraphqlField> ParseSelectionSet()
    {
        Expect("{");
        var fields = new List<GraphqlField>();

        while (!PeekIs("}"))
        {
            if (_position >= _tokens.Count)
                throw new GraphqlRequestException("Unclosed selection set.");
            fields.Add(ParseField());
        }

        Expect("}");
        return fields;
    }

    private GraphqlField ParseField()
    {
        var name = ReadIdentifier();
        var arguments = new Dictionary<string, int>();

        if (Match("("))
        {
            while (!PeekIs(")"))
            {
                var argumentName = ReadIdentifier();
                Expect(":");
                var value = ReadInteger();
                if (!arguments.TryAdd(argumentName, value))
                    throw new GraphqlRequestException($"Argument '{argumentName}' is provided more than once.");
                Match(",");
            }
            Expect(")");
        }

        var selection = PeekIs("{") ? ParseSelectionSet() : [];
        return new GraphqlField(name, arguments, selection);
    }

    private string ReadIdentifier()
    {
        if (_position >= _tokens.Count || !IsIdentifier(_tokens[_position]))
            throw new GraphqlRequestException("Expected a field or operation name.");
        return _tokens[_position++];
    }

    private int ReadInteger()
    {
        if (_position >= _tokens.Count ||
            !int.TryParse(_tokens[_position], out var value))
            throw new GraphqlRequestException("Arguments must use integer values.");
        _position++;
        return value;
    }

    private bool Match(string token)
    {
        if (!PeekIs(token))
            return false;
        _position++;
        return true;
    }

    private void Expect(string token)
    {
        if (!Match(token))
            throw new GraphqlRequestException($"Expected '{token}'.");
    }

    private bool PeekIs(string token) =>
        _position < _tokens.Count && string.Equals(_tokens[_position], token, StringComparison.Ordinal);

    private string Current() => _position < _tokens.Count ? _tokens[_position] : "end of query";

    private static bool IsIdentifier(string token) =>
        token.Length > 0 && (char.IsLetter(token[0]) || token[0] == '_');

    private static List<string> Tokenize(string query)
    {
        var tokens = new List<string>();
        for (var index = 0; index < query.Length;)
        {
            var current = query[index];
            if (char.IsWhiteSpace(current) || current == ',')
            {
                index++;
                continue;
            }

            if (current == '#')
            {
                while (index < query.Length && query[index] != '\n')
                    index++;
                continue;
            }

            if ("{}():".IndexOf(current) >= 0)
            {
                tokens.Add(current.ToString());
                index++;
                continue;
            }

            if (char.IsLetter(current) || current == '_')
            {
                var start = index++;
                while (index < query.Length &&
                       (char.IsLetterOrDigit(query[index]) || query[index] == '_'))
                    index++;
                tokens.Add(query[start..index]);
                continue;
            }

            if (char.IsDigit(current) || current == '-')
            {
                var start = index++;
                while (index < query.Length && char.IsDigit(query[index]))
                    index++;
                tokens.Add(query[start..index]);
                continue;
            }

            throw new GraphqlRequestException($"Unsupported character '{current}' in query.");
        }

        return tokens;
    }
}

internal sealed record GraphqlField(
    string Name,
    IReadOnlyDictionary<string, int> Arguments,
    IReadOnlyList<GraphqlField> Selection);

internal sealed class GraphqlRequestException(string message) : Exception(message);
