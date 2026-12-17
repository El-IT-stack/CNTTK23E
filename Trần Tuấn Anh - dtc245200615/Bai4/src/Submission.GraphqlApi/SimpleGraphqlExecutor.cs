using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

sealed class SimpleGraphqlExecutor(IReadOnlyList<Assignment> assignments)
{
    private static readonly string[] SupportedAssignmentFields =
    [
        "id",
        "title",
        "description",
        "dueDate",
        "isOpen",
        "submissionCount",
        "maxPoints"
    ];

    private static readonly Regex AssignmentSelectionRegex = new(
        @"assignments\s*\{\s*(?<fields>[A-Za-z0-9_\s]+?)\s*\}",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public GraphqlResponse Execute(string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return GraphqlResponse.FromError(
                "Truy van GraphQL khong duoc rong.");
        }

        var requestedFields = ParseAssignmentFields(query);
        if (requestedFields.Count == 0)
        {
            return GraphqlResponse.FromError(
                "Truy van can co dang: query { assignments { id title } }.");
        }

        var unsupportedFields = requestedFields
            .Where(field => !SupportedAssignmentFields.Contains(
                field,
                StringComparer.Ordinal))
            .ToArray();

        if (unsupportedFields.Length > 0)
        {
            return GraphqlResponse.FromError(
                $"Truong khong ho tro: {string.Join(", ", unsupportedFields)}. " +
                $"Cac truong ho tro: {string.Join(", ", SupportedAssignmentFields)}.");
        }

        var shapedAssignments = assignments
            .Select(assignment => ShapeAssignment(assignment, requestedFields))
            .ToArray();

        return GraphqlResponse.FromData(new Dictionary<string, object?>
        {
            ["assignments"] = shapedAssignments
        });
    }

    private static List<string> ParseAssignmentFields(string query)
    {
        var normalized = Regex.Replace(query, @"\s+", " ");
        var match = AssignmentSelectionRegex.Match(normalized);
        if (!match.Success)
        {
            return [];
        }

        // Distinct loai bo truong lap, dong thoi giu thu tu ban dau.
        return match.Groups["fields"].Value
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    private static Dictionary<string, object?> ShapeAssignment(
        Assignment assignment,
        IReadOnlyList<string> requestedFields)
    {
        var shaped = new Dictionary<string, object?>(StringComparer.Ordinal);

        foreach (var field in requestedFields)
        {
            shaped[field] = field switch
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

        return shaped;
    }
}

sealed record GraphqlResponse(
    Dictionary<string, object?>? Data,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string[]? Errors)
{
    [JsonIgnore]
    public bool HasErrors => Errors is { Length: > 0 };

    public static GraphqlResponse FromData(Dictionary<string, object?> data) =>
        new(data, null);

    public static GraphqlResponse FromError(string message) =>
        new(null, [message]);
}
