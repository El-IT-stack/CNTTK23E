using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

sealed class SimpleGraphqlExecutor(List<Assignment> assignments)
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

    public GraphqlResponse Execute(string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
            return GraphqlResponse.FromError("Truy van GraphQL khong duoc rong.");

        var requestedFields = ParseAssignmentFields(query);
        if (requestedFields.Count == 0)
            return GraphqlResponse.FromError(
                "Truy van can co dang: query { assignments { id title } }.");

        var unsupportedFields = requestedFields
            .Except(SupportedAssignmentFields, StringComparer.Ordinal)
            .ToArray();

        if (unsupportedFields.Length > 0)
            return GraphqlResponse.FromError(
                $"Truong khong ho tro: {string.Join(", ", unsupportedFields)}. Cac truong ho tro: {string.Join(", ", SupportedAssignmentFields)}");

        var shaped = assignments
            .Select(a => ShapeAssignment(a, requestedFields))
            .ToArray();

        return GraphqlResponse.FromData(new() { ["assignments"] = shaped });
    }

    private static List<string> ParseAssignmentFields(string query)
    {
        var normalized = Regex.Replace(query, @"\s+", " ");
        var match = Regex.Match(
            normalized,
            @"assignments\s*\{\s*(?<fields>[A-Za-z\s]+?)\s*\}",
            RegexOptions.IgnoreCase);

        if (!match.Success)
            return [];

        return match.Groups["fields"].Value
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    private static Dictionary<string, object?> ShapeAssignment(
        Assignment assignment,
        IReadOnlyList<string> requestedFields)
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
                "submissionCount" => assignment.Submissions.Count,
                "maxPoints" => assignment.MaxPoints,
                _ => null
            };
        }
        return shaped;
    }
}

record Assignment(
    int Id,
    string Title,
    string Description,
    DateOnly DueDate,
    bool IsOpen,
    List<Submission> Submissions,
    int MaxPoints);

record Submission(string StudentCode, string Status);
record GraphqlRequest(string? Query);

sealed record GraphqlResponse(
    Dictionary<string, object?>? Data,
    string[]? Errors)
{
    [JsonIgnore]
    public bool HasErrors => Errors is { Length: > 0 };

    public static GraphqlResponse FromData(Dictionary<string, object?> data)
        => new(data, null);

    public static GraphqlResponse FromError(string message)
        => new(null, [message]);
}
