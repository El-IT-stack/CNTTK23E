using System.Text.RegularExpressions;

namespace Submission.GraphqlApi;

public sealed class SimpleGraphqlExecutor(IReadOnlyList<Assignment> assignments)
{
    private static readonly string[] SupportedFields =
        ["id", "title", "description", "dueDate", "isOpen", "maxPoints", "submissionCount"];
    private static readonly Regex QueryPattern = new(
        @"^\s*(?:query(?:\s+\w+)?\s*)?\{\s*assignments\s*\{\s*(?<fields>[A-Za-z_][A-Za-z0-9_]*(?:\s+[A-Za-z_][A-Za-z0-9_]*)*)\s*\}\s*\}\s*$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public GraphqlExecutionResult ExecuteQuery(string query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return Error("Query must not be empty.");
        }

        var fields = ParseAssignmentFields(query);
        if (fields is null)
        {
            return Error("Query format is invalid. Expected { assignments { field ... } }.");
        }

        var unsupportedFields = fields.Except(SupportedFields, StringComparer.Ordinal).ToArray();
        if (unsupportedFields.Length > 0)
        {
            return Error($"Unsupported field(s): {string.Join(", ", unsupportedFields)}.");
        }

        var shapedAssignments = assignments.Select(assignment => ShapeAssignment(assignment, fields)).ToArray();
        return new GraphqlExecutionResult(StatusCodes.Status200OK,
            new { data = new Dictionary<string, object?> { ["assignments"] = shapedAssignments } });
    }

    public static string[]? ParseAssignmentFields(string query)
    {
        var match = QueryPattern.Match(query);
        return match.Success
            ? match.Groups["fields"].Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            : null;
    }

    private static Dictionary<string, object?> ShapeAssignment(Assignment assignment, IEnumerable<string> fields)
    {
        var values = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var field in fields)
        {
            values[field] = field switch
            {
                "id" => assignment.Id,
                "title" => assignment.Title,
                "description" => assignment.Description,
                "dueDate" => assignment.DueDate.ToString("yyyy-MM-dd"),
                "isOpen" => assignment.IsOpen,
                "maxPoints" => assignment.MaxPoints,
                "submissionCount" => assignment.Submissions.Count,
                _ => throw new InvalidOperationException($"Field was not validated: {field}")
            };
        }

        return values;
    }

    private static GraphqlExecutionResult Error(string message) =>
        new(StatusCodes.Status400BadRequest, new { errors = new[] { message } });
}

public sealed record GraphqlExecutionResult(int StatusCode, object Body);
