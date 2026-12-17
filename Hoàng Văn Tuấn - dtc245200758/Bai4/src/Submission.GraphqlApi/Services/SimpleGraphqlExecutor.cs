using System.Globalization;
using System.Text.RegularExpressions;
using Submission.GraphqlApi.Models;

namespace Submission.GraphqlApi.Services;

public sealed class SimpleGraphqlExecutor
{
    private static readonly Regex AssignmentListQuery = new(
        @"^\s*(?:query(?:\s+\w+)?\s*)?\{\s*assignments\s*\{(?<fields>[^{}]*)\}\s*\}\s*$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex FieldName = new(
        @"^[A-Za-z_][A-Za-z0-9_]*$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly HashSet<string> SupportedFields = new(StringComparer.Ordinal)
    {
        "id",
        "title",
        "description",
        "dueDate",
        "isOpen",
        "maxPoints",
        "submissionCount"
    };

    public GraphqlExecutionResult Execute(
        string query,
        IReadOnlyCollection<Assignment> assignments,
        IReadOnlyCollection<global::Submission.GraphqlApi.Models.Submission> submissions)
    {
        var match = AssignmentListQuery.Match(query);
        if (!match.Success)
        {
            return GraphqlExecutionResult.Failure(
                "Only the assignments list query is supported; arguments and nested fields are not supported.");
        }

        var fields = match.Groups["fields"].Value
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Where(field => field != ",")
            .ToArray();

        if (fields.Length == 0 || fields.Any(field => !FieldName.IsMatch(field)))
        {
            return GraphqlExecutionResult.Failure("Select at least one valid assignment field.");
        }

        var unsupportedField = fields.FirstOrDefault(field => !SupportedFields.Contains(field));
        if (unsupportedField is not null)
        {
            return GraphqlExecutionResult.Failure($"Field '{unsupportedField}' is not supported.");
        }

        var assignmentData = assignments.Select(assignment =>
        {
            var fieldValues = new Dictionary<string, object?>(StringComparer.Ordinal);
            foreach (var field in fields)
            {
                fieldValues[field] = field switch
                {
                    "id" => assignment.Id,
                    "title" => assignment.Title,
                    "description" => assignment.Description,
                    "dueDate" => assignment.DueDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    "isOpen" => assignment.IsOpen,
                    "maxPoints" => assignment.MaxPoints,
                    "submissionCount" => submissions.Count(submission => submission.AssignmentId == assignment.Id),
                    _ => throw new InvalidOperationException($"No resolver exists for field '{field}'.")
                };
            }

            return fieldValues;
        }).ToArray();

        return GraphqlExecutionResult.Success(new Dictionary<string, object?>
        {
            ["assignments"] = assignmentData
        });
    }
}

public sealed record GraphqlExecutionResult(
    Dictionary<string, object?>? Data,
    IReadOnlyList<string>? Errors)
{
    public static GraphqlExecutionResult Success(Dictionary<string, object?> data) => new(data, null);

    public static GraphqlExecutionResult Failure(string error) => new(null, new[] { error });
}
