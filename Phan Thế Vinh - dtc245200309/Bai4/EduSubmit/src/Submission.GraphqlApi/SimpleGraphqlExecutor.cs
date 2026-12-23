using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace EduSubmit;

public sealed record GraphqlError(string Message);

public sealed record GraphqlResponse(
    object? Data,
    IReadOnlyList<GraphqlError>? Errors = null)
{
    [JsonIgnore]
    public bool HasErrors => Errors is { Count: > 0 };
}

public sealed class SimpleGraphqlExecutor
{
    public static readonly IReadOnlyList<string> SupportedAssignmentFields =
    [
        "id",
        "title",
        "description",
        "dueDate",
        "isOpen",
        "submissionCount",
        "maxPoints"
    ];

    private static readonly Regex AssignmentsQueryRegex = new(
        @"^\s*(?:query(?:\s+[A-Za-z_]\w*)?\s*)?\{\s*assignments\s*\{([^{}]*)\}\s*\}\s*$",
        RegexOptions.Compiled);

    private readonly IReadOnlyList<Assignment> _assignments;

    public SimpleGraphqlExecutor(IReadOnlyList<Assignment> assignments)
    {
        _assignments = assignments;
    }

    public GraphqlResponse Execute(string? query)
    {
        // Nấc 1: Kiểm tra truy vấn rỗng hoặc chỉ chứa khoảng trắng
        if (string.IsNullOrWhiteSpace(query))
        {
            return Error("Truy vấn GraphQL không được để trống.");
        }

        // Nấc 2: Kiểm tra cấu trúc assignments { ... }
        var match = AssignmentsQueryRegex.Match(query);
        if (!match.Success)
        {
            return Error("Truy vấn không đúng dạng hỗ trợ: { assignments { <fields> } }.");
        }

        var fields = match.Groups[1].Value
            .Split([' ', '\t', '\r', '\n', ','], StringSplitOptions.RemoveEmptyEntries)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (fields.Count == 0)
        {
            return Error("Cần chỉ định ít nhất một trường trong assignments { ... }.");
        }

        // Nấc 3: Kiểm tra danh sách trường hợp lệ (phân biệt hoa thường theo Ordinal)
        var unsupportedFields = fields
            .Except(SupportedAssignmentFields, StringComparer.Ordinal)
            .ToList();

        if (unsupportedFields.Count > 0)
        {
            return Error(
                $"Trường không được hỗ trợ: {string.Join(", ", unsupportedFields)}. " +
                $"Các trường hợp lệ: {string.Join(", ", SupportedAssignmentFields)}.");
        }

        var shapedAssignments = _assignments
            .Select(assignment => ShapeAssignment(assignment, fields))
            .ToList();

        return new GraphqlResponse(new { assignments = shapedAssignments });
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
                "maxPoints" => assignment.MaxPoints,
                _ => null
            };
        }

        return result;
    }

    private static GraphqlResponse Error(string message) =>
        new(Data: null, Errors: [new GraphqlError(message)]);
}
