using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

public sealed class SimpleGraphqlExecutor(IReadOnlyList<Assignment> assignments)
{
    private static readonly string[] SupportedAssignmentFields =
    [
        "id",
        "title",
        "description",
        "dueDate",
        "isOpen",
        "maxPoints",
        "submissionCount"
    ];

    public GraphqlResponse Execute(string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return GraphqlResponse.FromErrors("Truy van GraphQL khong duoc rong.");
        }

        var requestedFields = ParseAssignmentFields(query);
        if (requestedFields.Count == 0)
        {
            return GraphqlResponse.FromErrors("Truy van can co dang: query { assignments { id title } }.");
        }

        var invalidFields = requestedFields
            .Except(SupportedAssignmentFields, StringComparer.Ordinal)
            .ToList();

        if (invalidFields.Count > 0)
        {
            return GraphqlResponse.FromErrors(
                $"Truong khong ho tro: {string.Join(", ", invalidFields)}. Cac truong ho tro: id, title, description, dueDate, isOpen, maxPoints, submissionCount");
        }

        var shaped = assignments
            .Select(assignment => ShapeAssignment(assignment, requestedFields))
            .ToList();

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
        {
            return [];
        }

        return match.Groups["fields"].Value
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    private static Dictionary<string, object?> ShapeAssignment(
        Assignment assignment,
        IReadOnlyList<string> requestedFields)
    {
        var result = new Dictionary<string, object?>(requestedFields.Count, StringComparer.Ordinal);

        foreach (var field in requestedFields)
        {
            result[field] = field switch
            {
                "id" => assignment.Id,
                "title" => assignment.Title,
                "description" => assignment.Description,
                "dueDate" => assignment.DueDate.ToString("yyyy-MM-dd"),
                "isOpen" => assignment.IsOpen,
                "maxPoints" => assignment.MaxPoints,
                "submissionCount" => assignment.Submissions.Count,
                _ => throw new InvalidOperationException($"Unsupported field: {field}")
            };
        }

        return result;
    }
}

public sealed record GraphqlResponse(Dictionary<string, object?>? Data, string[]? Errors)
{
    [JsonIgnore]
    public bool HasErrors => Errors is { Length: > 0 };

    public static GraphqlResponse FromData(Dictionary<string, object?> data) =>
        new(data, null);

    public static GraphqlResponse FromErrors(params string[] errors) =>
        new(null, errors);
}
