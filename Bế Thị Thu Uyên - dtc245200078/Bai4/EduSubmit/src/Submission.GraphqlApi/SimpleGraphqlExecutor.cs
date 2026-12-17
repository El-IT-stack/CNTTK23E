using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Submission.GraphqlApi;

public record Assignment(
    int Id,
    string Title,
    string Description,
    DateOnly DueDate,
    bool IsOpen,
    List<Submission> Submissions);

public record Submission(string StudentCode, string Status);

public record GraphqlRequest(string? Query);

public record GraphqlError(string Message);

public record GraphqlResponse(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    object? Data = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    List<GraphqlError>? Errors = null)
{
    [JsonIgnore]
    public bool HasErrors => Errors is { Count: > 0 };

    public static GraphqlResponse FromData(object data) => new(Data: data);

    public static GraphqlResponse FromError(string message) =>
        new(Errors: [new GraphqlError(message)]);
}

public sealed partial class SimpleGraphqlExecutor(List<Assignment> assignments)
{
    private static readonly string[] SupportedAssignmentFields =
        ["id", "title", "description", "dueDate", "isOpen", "submissionCount"];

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

        return GraphqlResponse.FromData(new { assignments = shapedAssignments });
    }

    private static Dictionary<string, object?> ShapeAssignment(
        Assignment assignment, IReadOnlyList<string> requestedFields)
    {
        var shaped = new Dictionary<string, object?>();
        foreach (var field in requestedFields)
        {
            shaped[field] = field switch
            {
                "id"              => assignment.Id,
                "title"           => assignment.Title,
                "description"     => assignment.Description,
                "dueDate"         => assignment.DueDate.ToString("yyyy-MM-dd"),
                "isOpen"          => assignment.IsOpen,
                "submissionCount" => assignment.Submissions.Count,
                _                 => null
            };
        }
        return shaped;
    }

    private static List<string> ParseAssignmentFields(string query)
    {
        var match = AssignmentQueryRegex().Match(query.Trim());
        if (!match.Success) return [];

        return match.Groups["fields"].Value
            .Split([' ', '\t', '\r', '\n', ','], StringSplitOptions.RemoveEmptyEntries)
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    [GeneratedRegex(@"^(?:query\s*)?\{\s*assignments\s*\{\s*(?<fields>[A-Za-z0-9_,\s]+?)\s*\}\s*\}$")]
    private static partial Regex AssignmentQueryRegex();
}