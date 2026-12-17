using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace EduSubmit.Api;

public record AssignmentItem(
    int Id,
    string Title,
    string Description,
    bool IsOpen);

public record SubmissionItem(
    Guid Id,
    int AssignmentId,
    string StudentCode,
    string RepositoryUrl,
    string Status,
    DateTimeOffset SubmittedAt);

public record GraphqlRequest(string? Query);

public record GraphqlError(string Message);

public record GraphqlResponse(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] object? Data = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] List<GraphqlError>? Errors = null);

public static class SimpleGraphqlExecutor
{
    public const string SdlSchema = """
        type Assignment {
            id: ID!
            title: String!
            description: String!
            isOpen: Boolean!
            submissionCount: Int!
        }

        type Query {
            assignments: [Assignment!]!
        }
        """;

    private static readonly HashSet<string> AllowedFields =
    [
        "id",
        "title",
        "description",
        "isOpen",
        "submissionCount"
    ];

    /// <summary>
    /// Phân tích danh sách trường được yêu cầu trong truy vấn dạng <c>assignments { ... }</c>.
    /// </summary>
    public static List<string> ParseAssignmentFields(string query)
    {
        var normalized = Regex.Replace(query, @"\s+", " ").Trim();
        var match = Regex.Match(normalized, @"^(?:query\s*)?\{\s*assignments\s*\{\s*(?<fields>[^{}]+?)\s*\}\s*\}$");
        if (!match.Success)
        {
            return [];
        }

        return match.Groups["fields"].Value
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Distinct()
            .ToList();
    }

    /// <summary>
    /// Thực thi truy vấn GraphQL tối giản theo 4 nấc kiểm tra và trả về HTTP 200 hoặc 400.
    /// </summary>
    public static (bool IsValid, GraphqlResponse Response) ExecuteQuery(
        string? query,
        IReadOnlyList<AssignmentItem> assignments,
        IReadOnlyList<SubmissionItem> submissions)
    {
        // Nấc 1: Kiểm tra query rỗng hoặc null
        if (string.IsNullOrWhiteSpace(query))
        {
            return (false, new GraphqlResponse(
                Errors: [new GraphqlError("Query khong duoc de trong.")]));
        }

        // Nấc 2: Kiểm tra cú pháp assignments { ... }
        var fields = ParseAssignmentFields(query);
        if (fields.Count == 0)
        {
            return (false, new GraphqlResponse(
                Errors: [new GraphqlError("Truy van khong hop le. Dung dinh dang: query { assignments { id title ... } }.")]));
        }

        // Nấc 3: Kiểm tra danh sách trường hợp lệ
        var unsupported = fields.Where(f => !AllowedFields.Contains(f)).ToList();
        if (unsupported.Count > 0)
        {
            return (false, new GraphqlResponse(
                Errors: [new GraphqlError($"Truong khong ho tro: {string.Join(", ", unsupported)}.")]));
        }

        // Nấc 4: Gọi bộ phân giải ShapeAssignment (bao gồm tính submissionCount khi được hỏi)
        var shapedAssignments = assignments
            .Select(assignment => ShapeAssignment(assignment, fields, submissions))
            .ToList();

        return (true, new GraphqlResponse(Data: new { assignments = shapedAssignments }));
    }

    /// <summary>
    /// Bộ phân giải định hình từng Assignment theo đúng các trường mà máy khách yêu cầu.
    /// </summary>
    public static Dictionary<string, object?> ShapeAssignment(
        AssignmentItem assignment,
        List<string> fields,
        IReadOnlyList<SubmissionItem> submissions)
    {
        var result = new Dictionary<string, object?>();
        foreach (var field in fields)
        {
            result[field] = field switch
            {
                "id" => assignment.Id,
                "title" => assignment.Title,
                "description" => assignment.Description,
                "isOpen" => assignment.IsOpen,
                "submissionCount" => submissions.Count(s => s.AssignmentId == assignment.Id),
                _ => null
            };
        }

        return result;
    }
}
