using System.Text.Json;
using System.Text.Json.Serialization;

namespace Submission.GraphqlApi;

public record Assignment(
    int Id,
    string Title,
    string Description,
    DateOnly DueDate,
    bool IsOpen,
    int MaxPoints,
    List<Submission> Submissions);

public record Submission(string StudentCode, string Status);

public record GraphqlRequest(
    string? Query,
    Dictionary<string, JsonElement>? Variables = null,
    string? OperationName = null);

public sealed record GraphqlResponse(
    Dictionary<string, object?>? Data,
    string[]? Errors)
{
    [JsonIgnore]
    public bool HasErrors => Errors is { Length: > 0 };

    public static GraphqlResponse FromData(Dictionary<string, object?> data) => new(data, null);
    public static GraphqlResponse FromError(string message) => new(null, [message]);
}

public sealed class EduSchema
{
    public const string Sdl = """
        type Assignment {
          id: ID!
          title: String!
          description: String!
          dueDate: String!
          isOpen: Boolean!
          maxPoints: Int!
          submissionCount: Int!
          submissions(status: String): [Submission!]!
        }

        type Submission {
          studentCode: String!
          status: String!
        }

        type Query {
          assignments(isOpen: Boolean): [Assignment!]!
          assignment(id: ID!): Assignment
        }

        type Mutation {
          submitAssignment(assignmentId: ID!, studentCode: String!): Submission!
        }
        """;

    private readonly List<Assignment> _assignments;

    public EduSchema(List<Assignment> assignments) => _assignments = assignments;

    public GraphqlResponse Execute(GraphqlRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Query))
            return GraphqlResponse.FromError("Truy van GraphQL khong duoc rong.");

        try
        {
            var vars = ConvertVariables(request.Variables);
            var doc = GraphqlParser.Parse(request.Query, vars);

            return doc.OperationType == "mutation"
                ? ExecuteMutation(doc)
                : ExecuteQuery(doc);
        }
        catch (GraphqlSyntaxException ex)
        {
            return GraphqlResponse.FromError(ex.Message);
        }
        catch (SchemaValidationException ex)
        {
            return GraphqlResponse.FromError(ex.Message);
        }
    }

    private GraphqlResponse ExecuteQuery(GraphqlDocument doc)
    {
        var data = new Dictionary<string, object?>();
        foreach (var root in doc.Selections)
        {
            data[root.ResponseKey] = root.Name switch
            {
                "assignments" => ResolveAssignments(root),
                "assignment"  => ResolveSingleAssignment(root),
                _ => throw new SchemaValidationException($"Truong goc '{root.Name}' khong ton tai trong kieu Query.")
            };
        }
        return GraphqlResponse.FromData(data);
    }

    private GraphqlResponse ExecuteMutation(GraphqlDocument doc)
    {
        var data = new Dictionary<string, object?>();
        foreach (var root in doc.Selections)
        {
            data[root.ResponseKey] = root.Name switch
            {
                "submitAssignment" => ResolveSubmitAssignment(root),
                _ => throw new SchemaValidationException($"Mutation '{root.Name}' khong ton tai trong kieu Mutation.")
            };
        }
        return GraphqlResponse.FromData(data);
    }

    private object?[] ResolveAssignments(SelectionField field)
    {
        if (field.Selection is null or { Count: 0 })
            throw new SchemaValidationException("Truong 'assignments' tra ve kieu Assignment, can chon truong con { ... }.");

        IEnumerable<Assignment> items = _assignments;
        if (field.Arguments.TryGetValue("isOpen", out var isOpenObj) && isOpenObj is bool isOpen)
        {
            items = items.Where(a => a.IsOpen == isOpen);
        }

        return items.Select(a => ShapeAssignment(a, field.Selection)).ToArray();
    }

    private Dictionary<string, object?>? ResolveSingleAssignment(SelectionField field)
    {
        if (field.Selection is null or { Count: 0 })
            throw new SchemaValidationException("Truong 'assignment' tra ve kieu Assignment, can chon truong con { ... }.");

        if (!field.Arguments.TryGetValue("id", out var idObj) || !TryToInt(idObj, out int id))
            throw new SchemaValidationException("Truong 'assignment(id: ID!)' can tham so id la so nguyen.");

        var item = _assignments.FirstOrDefault(a => a.Id == id);
        return item is null ? null : ShapeAssignment(item, field.Selection);
    }

    private Dictionary<string, object?> ResolveSubmitAssignment(SelectionField field)
    {
        if (field.Selection is null or { Count: 0 })
            throw new SchemaValidationException("Mutation 'submitAssignment' tra ve kieu Submission, bat buoc chon truong con { ... }.");

        if (!field.Arguments.TryGetValue("assignmentId", out var idObj) || !TryToInt(idObj, out int assignmentId))
            throw new SchemaValidationException("Thieu tham so hop le 'assignmentId'.");

        if (!field.Arguments.TryGetValue("studentCode", out var codeObj) || codeObj is not string studentCode || string.IsNullOrWhiteSpace(studentCode))
            throw new SchemaValidationException("Thieu tham so hop le 'studentCode'.");

        var assignment = _assignments.FirstOrDefault(a => a.Id == assignmentId)
            ?? throw new SchemaValidationException($"Khong tim thay bai tap co id = {assignmentId}.");

        if (!assignment.IsOpen)
            throw new SchemaValidationException($"Bai tap {assignmentId} da dong, khong nhan bai nop.");

        var submission = new Submission(studentCode.Trim(), "received");
        assignment.Submissions.Add(submission);

        return ShapeSubmission(submission, field.Selection);
    }

    private static Dictionary<string, object?> ShapeAssignment(Assignment a, IReadOnlyList<SelectionField> fields)
    {
        var result = new Dictionary<string, object?>();
        foreach (var f in fields)
        {
            result[f.ResponseKey] = f.Name switch
            {
                "id"              => a.Id,
                "title"           => a.Title,
                "description"     => a.Description,
                "dueDate"         => a.DueDate.ToString("yyyy-MM-dd"),
                "isOpen"          => a.IsOpen,
                "maxPoints"       => a.MaxPoints,
                "submissionCount" => a.Submissions.Count,
                "submissions"     => ResolveSubmissions(a, f),
                _ => throw new SchemaValidationException($"Truong '{f.Name}' khong co trong kieu Assignment.")
            };
        }
        return result;
    }

    private static object?[] ResolveSubmissions(Assignment assignment, SelectionField field)
    {
        if (field.Selection is null or { Count: 0 })
            throw new SchemaValidationException("Truong 'submissions' tra ve kieu Submission, can chon truong con { ... }.");

        string? statusFilter = field.Arguments.TryGetValue("status", out var st) ? st as string : null;
        return assignment.Submissions
            .Where(s => statusFilter is null || string.Equals(s.Status, statusFilter, StringComparison.Ordinal))
            .Select(s => ShapeSubmission(s, field.Selection))
            .ToArray();
    }

    private static Dictionary<string, object?> ShapeSubmission(Submission s, IReadOnlyList<SelectionField> fields)
    {
        var result = new Dictionary<string, object?>();
        foreach (var f in fields)
        {
            result[f.ResponseKey] = f.Name switch
            {
                "studentCode" => s.StudentCode,
                "status"      => s.Status,
                _ => throw new SchemaValidationException($"Truong '{f.Name}' khong co trong kieu Submission.")
            };
        }
        return result;
    }

    private static Dictionary<string, object?> ConvertVariables(Dictionary<string, JsonElement>? raw)
    {
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        if (raw is null) return result;

        foreach (var (key, el) in raw)
        {
            result[key] = el.ValueKind switch
            {
                JsonValueKind.String => el.GetString(),
                JsonValueKind.Number when el.TryGetInt32(out int i) => i,
                JsonValueKind.True   => true,
                JsonValueKind.False  => false,
                JsonValueKind.Null   => null,
                _ => el.ToString()
            };
        }
        return result;
    }

    private static bool TryToInt(object? val, out int id)
    {
        switch (val)
        {
            case int i:
                id = i;
                return true;
            case string s when int.TryParse(s, out int parsed):
                id = parsed;
                return true;
            default:
                id = 0;
                return false;
        }
    }

    private sealed class SchemaValidationException(string message) : Exception(message);
}
