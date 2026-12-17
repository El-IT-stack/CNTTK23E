using System.Text.RegularExpressions;

record Assignment(int Id, string Title, string Description, DateOnly DueDate, bool IsOpen, int MaxPoints, List<Submission> Submissions);
record Submission(string StudentCode, string Status);

record GraphqlRequest(string? Query);
record GraphqlError(string Message);
record GraphqlResponse(object? Data, List<GraphqlError>? Errors)
{
    public bool HasErrors => Errors is { Count: > 0 };
    public static GraphqlResponse FromData(object data) => new(data, null);
    public static GraphqlResponse FromError(string message) => new(null, [new GraphqlError(message)]);
}

sealed class SimpleGraphqlExecutor(List<Assignment> assignments)
{
    private static readonly string[] SupportedAssignmentFields =
        ["id", "title", "description", "dueDate", "isOpen", "maxPoints", "submissionCount"];

    public GraphqlResponse Execute(string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
            return GraphqlResponse.FromError("Truy van GraphQL khong duoc rong.");

        var requestedFields = ParseAssignmentFields(query);
        if (requestedFields.Count == 0)
            return GraphqlResponse.FromError("Truy van can co dang: query { assignments { id title } }.");

        var unsupportedFields = requestedFields
            .Except(SupportedAssignmentFields, StringComparer.Ordinal)
            .ToArray();

        if (unsupportedFields.Length > 0)
            return GraphqlResponse.FromError($"Truong khong ho tro: {string.Join(", ", unsupportedFields)}.");

        var shapedAssignments = assignments
            .Select(a => ShapeAssignment(a, requestedFields))
            .ToList();

        return GraphqlResponse.FromData(new { assignments = shapedAssignments });
    }

    private static List<string> ParseAssignmentFields(string query)
    {
        var match = Regex.Match(query, @"assignments\s*\{([^{}]*)\}", RegexOptions.Singleline);
        if (!match.Success) return [];

        return Regex.Matches(match.Groups[1].Value, @"[A-Za-z_][A-Za-z0-9_]*")
            .Select(m => m.Value)
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    private static Dictionary<string, object?> ShapeAssignment(Assignment assignment, IReadOnlyList<string> requestedFields)
    {
        var shaped = new Dictionary<string, object?>();
        foreach (var field in requestedFields)
        {
            shaped[field] = field switch
            {
                "id" => assignment.Id,
                "title" => assignment.Title,
                "description" => assignment.Description,
                "dueDate" => assignment.DueDate.ToString("yyyy-MM-dd"),
                "isOpen" => assignment.IsOpen,
                "maxPoints" => assignment.MaxPoints,
                "submissionCount" => assignment.Submissions.Count,
                _ => null
            };
        }
        return shaped;
    }
}