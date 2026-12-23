using System.Text.RegularExpressions;

namespace Submission.GraphqlApi;

public sealed record Assignment(
    int Id,
    string Title,
    string Description,
    DateOnly DueDate,
    bool IsOpen,
    List<Submission> Submissions);

public sealed record Submission(string StudentCode, string Status);

public sealed record GraphqlRequest(string? Query);

public sealed record GraphqlResponse(object? Data, IReadOnlyList<string>? Errors)
{
    public bool HasErrors => Errors is { Count: > 0 };

    public static GraphqlResponse FromError(string message) => new(null, [message]);
}

public sealed class SimpleGraphqlExecutor(IReadOnlyList<Assignment> assignments)
{
    private static readonly string[] SupportedAssignmentFields =
    [
        "id",
        "title",
        "description",
        "dueDate",
        "isOpen",
        "submissionCount"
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
                $"Truong khong ho tro: {string.Join(", ", unsupportedFields)}.");

        var shapedAssignments = assignments
            .Select(assignment => ShapeAssignment(assignment, requestedFields))
            .ToList();

        return new GraphqlResponse(new { assignments = shapedAssignments }, null);
    }

    private static List<string> ParseAssignmentFields(string query)
    {
        var match = Regex.Match(
            query,
            @"assignments\s*\{(?<fields>[^{}]+)\}",
            RegexOptions.Singleline);

        if (!match.Success)
            return [];

        return match.Groups["fields"].Value
            .Split([' ', '\r', '\n', '\t', ','], StringSplitOptions.RemoveEmptyEntries)
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    private static Dictionary<string, object?> ShapeAssignment(
        Assignment assignment,
        IReadOnlyList<string> fields)
    {
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);

        foreach (var field in fields)
        {
            result[field] = field switch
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

        return result;
    }
}