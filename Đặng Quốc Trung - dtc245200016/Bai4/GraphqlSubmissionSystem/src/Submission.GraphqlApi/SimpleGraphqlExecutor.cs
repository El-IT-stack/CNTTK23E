using System.Text.RegularExpressions;

internal sealed class SimpleGraphqlExecutor(IReadOnlyList<Assignment> assignments)
{
    private static readonly HashSet<string> SupportedFields =
    [
        "id", "title", "description", "dueDate", "isOpen", "submissionCount", "maxPoints"
    ];

    private static readonly Regex WhitespaceRegex = new(@"\s+", RegexOptions.Compiled);
    private static readonly Regex AssignmentsSelectionRegex = new(
        @"\bassignments\s*\{\s*(?<fields>[^{}]*)\}",
        RegexOptions.Compiled);

    internal GraphqlExecutionResult Execute(string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return Error("Truy van khong duoc de trong.");
        }

        var requestedFields = ParseFields(query);
        if (requestedFields is null)
        {
            return Error("Truy van khong dung dang assignments { ... }.");
        }

        var unsupportedField = requestedFields.FirstOrDefault(field => !SupportedFields.Contains(field));
        if (unsupportedField is not null)
        {
            return Error($"Truong khong ho tro: {unsupportedField}");
        }

        var data = new Dictionary<string, object?>
        {
            ["assignments"] = assignments
                .Select(assignment => ShapeAssignment(assignment, requestedFields))
                .ToArray()
        };

        return new GraphqlExecutionResult(
            StatusCodes.Status200OK,
            new GraphqlResponse(data, null));
    }

    internal static Dictionary<string, object?> ShapeAssignment(
        Assignment assignment,
        IReadOnlyList<string> requestedFields)
    {
        var shapedAssignment = new Dictionary<string, object?>();

        foreach (var field in requestedFields)
        {
            shapedAssignment[field] = field switch
            {
                "id" => assignment.Id,
                "title" => assignment.Title,
                "description" => assignment.Description,
                "dueDate" => assignment.DueDate.ToString("yyyy-MM-dd"),
                "isOpen" => assignment.IsOpen,
                "submissionCount" => assignment.Submissions.Count,
                "maxPoints" => assignment.MaxPoints,
                _ => null
            };
        }

        return shapedAssignment;
    }

    private static IReadOnlyList<string>? ParseFields(string query)
    {
        var normalizedQuery = WhitespaceRegex.Replace(query, " ").Trim();
        var match = AssignmentsSelectionRegex.Match(normalizedQuery);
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
}
