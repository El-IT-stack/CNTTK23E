
using System.Text.RegularExpressions;

sealed class SimpleGraphqlExecutor
{
    private readonly List<Assignment> _assignments;

    private static readonly HashSet<string> SupportedFields =
        new(StringComparer.Ordinal)
        {
            "id",
            "title",
            "description",
            "dueDate",
            "isOpen",
            "submissionCount"
        };

    public SimpleGraphqlExecutor(List<Assignment> assignments)
    {
        _assignments = assignments;
    }

    public GraphqlResponse Execute(string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return GraphqlResponse.FromError(
                "Truy van GraphQL khong duoc rong."
            );
        }

        var fields = ParseAssignmentFields(query);

        if (fields.Count == 0)
        {
            return GraphqlResponse.FromError(
                "Truy van can co dang: query { assignments { id title } }."
            );
        }

        var unsupported = fields
            .Where(field => !SupportedFields.Contains(field))
            .ToArray();

        if (unsupported.Length > 0)
        {
            return GraphqlResponse.FromError(
                $"Truong khong ho tro: {string.Join(", ", unsupported)}. " +
                "Cac truong ho tro: id, title, description, dueDate, " +
                "isOpen, submissionCount."
            );
        }

        var result = _assignments
            .Select(assignment => ShapeAssignment(assignment, fields))
            .ToArray();

        return GraphqlResponse.FromData(
            new Dictionary<string, object?>
            {
                ["assignments"] = result
            }
        );
    }

    private static List<string> ParseAssignmentFields(string query)
    {
        var normalized = Regex.Replace(query, @"\s+", " ");

        var match = Regex.Match(
            normalized,
            @"assignments\s*\{\s*(?<fields>[A-Za-z\s]+?)\s*\}",
            RegexOptions.IgnoreCase
        );

        if (!match.Success)
            return [];

        return match.Groups["fields"].Value
            .Split(
                ' ',
                StringSplitOptions.RemoveEmptyEntries |
                StringSplitOptions.TrimEntries
            )
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    private static Dictionary<string, object?> ShapeAssignment(
        Assignment assignment,
        List<string> fields
    )
    {
        var shaped = new Dictionary<string, object?>();

        foreach (var field in fields)
        {
            shaped[field] = field switch
            {
                "id" => assignment.Id,
                "title" => assignment.Title,
                "description" => assignment.Description,
                "dueDate" => assignment.DueDate.ToString("yyyy-MM-dd"),
                "isOpen" => assignment.IsOpen,
                "submissionCount" => assignment.Submissions.Count,
                _ => null
            };
        }

        return shaped;
    }
}
