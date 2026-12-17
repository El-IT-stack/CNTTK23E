using System.Globalization;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

internal sealed class SimpleGraphqlExecutor
{
    private static readonly HashSet<string> SupportedAssignmentFields =
    [
        "id",
        "title",
        "description",
        "dueDate",
        "isOpen",
        "submissionCount"
    ];

    private static readonly Regex AssignmentFieldsRegex = new(
        @"^\s*(?:query(?:\s+[A-Za-z_][A-Za-z0-9_]*)?\s*)?\{\s*assignments\s*\{\s*(?<fields>[A-Za-z]+(?:\s+[A-Za-z]+)*)?\s*\}\s*\}\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private readonly IReadOnlyList<Assignment> _assignments;

    public SimpleGraphqlExecutor(IReadOnlyList<Assignment> assignments)
    {
        _assignments = assignments;
    }

    public GraphqlResponse Execute(string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return GraphqlResponse.FromError("Truy van GraphQL khong duoc rong.");
        }

        var requestedFields = ParseAssignmentFields(query);
        if (requestedFields.Count == 0)
        {
            return GraphqlResponse.FromError(
                "Truy van khong dung dinh dang. Dung: query { assignments { id title } }.");
        }

        var unsupportedFields = requestedFields
            .Where(field => !SupportedAssignmentFields.Contains(field))
            .ToArray();
        if (unsupportedFields.Length > 0)
        {
            return GraphqlResponse.FromError(
                $"Truong khong ho tro: {string.Join(", ", unsupportedFields)}.");
        }

        var shapedAssignments = _assignments
            .Select(assignment => ShapeAssignment(assignment, requestedFields))
            .ToArray();

        return GraphqlResponse.FromData(new Dictionary<string, object?>
        {
            ["assignments"] = shapedAssignments
        });
    }

    private static List<string> ParseAssignmentFields(string query)
    {
        var match = AssignmentFieldsRegex.Match(query);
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
        var shapedAssignment = new Dictionary<string, object?>();

        foreach (var field in requestedFields)
        {
            shapedAssignment[field] = field switch
            {
                "id" => assignment.Id,
                "title" => assignment.Title,
                "description" => assignment.Description,
                "dueDate" => assignment.DueDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                "isOpen" => assignment.IsOpen,
                "submissionCount" => assignment.Submissions.Count,
                _ => throw new InvalidOperationException($"Unexpected validated field '{field}'.")
            };
        }

        return shapedAssignment;
    }
}

internal sealed record GraphqlResponse(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    Dictionary<string, object?>? Data,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string[]? Errors)
{
    public static GraphqlResponse FromData(Dictionary<string, object?> data) => new(data, null);

    public static GraphqlResponse FromError(string message) => new(null, [message]);
}
