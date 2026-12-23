using System.Globalization;
using System.Text.RegularExpressions;

sealed class SimpleGraphqlExecutor(IReadOnlyList<Assignment> assignments)
{
    private static readonly HashSet<string> SupportedAssignmentFields =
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
            return GraphqlResponse.FromError("Truy van GraphQL khong duoc rong.");
        }

        var requestedFields = ParseAssignmentFields(query);
        if (requestedFields.Count == 0)
        {
            return GraphqlResponse.FromError(
                "Truy van can co dang: query { assignments { id title } }.");
        }

        var unsupportedFields = requestedFields
            .Where(field => !SupportedAssignmentFields.Contains(field))
            .ToArray();
        if (unsupportedFields.Length > 0)
        {
            return GraphqlResponse.FromError(
                $"Truong khong ho tro: {string.Join(", ", unsupportedFields)}.");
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
        const string pattern =
            @"^\s*(?:query(?:\s+[A-Za-z_][A-Za-z0-9_]*)?\s*)?\{\s*assignments\s*\{\s*(?<fields>[A-Za-z\s]+?)\s*\}\s*\}\s*$";
        var normalizedQuery = Regex.Replace(query, @"\s+", " ");
        var match = Regex.Match(normalizedQuery, pattern, RegexOptions.CultureInvariant);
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
        var shaped = new Dictionary<string, object?>();
        foreach (var field in requestedFields)
        {
            shaped[field] = field switch
            {
                "id" => assignment.Id,
                "title" => assignment.Title,
                "description" => assignment.Description,
                "dueDate" => assignment.DueDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                "isOpen" => assignment.IsOpen,
                "maxPoints" => assignment.MaxPoints,
                "submissionCount" => assignment.Submissions.Count,
                _ => throw new InvalidOperationException(
                    $"Validated field '{field}' has no resolver.")
            };
        }

        return shaped;
    }
}
