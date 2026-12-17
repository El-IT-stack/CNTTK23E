using System.Globalization;

sealed class SimpleGraphqlExecutor(IReadOnlyList<Assignment> assignments)
{
    private static readonly string[] SupportedAssignmentFields =
        ["id", "title", "description", "dueDate", "isOpen", "submissionCount", "maxPoints", "submissions"];
    private static readonly string[] SupportedSubmissionFields = ["studentCode", "status"];

    public GraphqlResponse Execute(string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
            return GraphqlResponse.FromError("Truy van GraphQL khong duoc rong.");
        if (query.Length > 8192)
            return GraphqlResponse.FromError("Truy van vuot gioi han 8192 ky tu.");
        try
        {
            var roots = new GraphqlParser(query).Parse();
            // Kiểm tra toàn bộ cây trước khi gọi bất cứ resolver nào.
            foreach (var root in roots)
            {
                if (root.Name != "assignments")
                    throw new FormatException($"Truong goc khong ho tro: {root.Name}. Chi ho tro assignments.");
                if (root.Selection is null) throw new FormatException("assignments can tap chon truong con.");
                ValidateAssignment(root.Selection);
            }
            return GraphqlResponse.FromData(new()
            {
                ["assignments"] = assignments.Select(a => ShapeAssignment(a, roots[0].Selection!)).ToArray()
            });
        }
        catch (FormatException exception)
        {
            return GraphqlResponse.FromError(exception.Message);
        }
    }

    private static void ValidateAssignment(IReadOnlyList<Field> fields)
    {
        foreach (var field in fields)
        {
            if (!SupportedAssignmentFields.Contains(field.Name, StringComparer.Ordinal))
                throw new FormatException($"Truong khong ho tro: {field.Name}. Kieu Assignment.");
            if (field.Name == "submissions")
            {
                if (field.Selection is null) throw new FormatException("submissions can tap chon truong con.");
                foreach (var child in field.Selection)
                {
                    if (!SupportedSubmissionFields.Contains(child.Name, StringComparer.Ordinal))
                        throw new FormatException($"Truong khong ho tro: {child.Name}. Kieu Submission.");
                    if (child.Selection is not null) throw new FormatException($"Truong scalar {child.Name} khong co truong con.");
                }
            }
            else if (field.Selection is not null)
                throw new FormatException($"Truong scalar {field.Name} khong co truong con.");
        }
    }

    private static Dictionary<string, object?> ShapeAssignment(Assignment assignment, IReadOnlyList<Field> fields)
    {
        var shaped = new Dictionary<string, object?>();
        foreach (var field in fields)
            shaped[field.Name] = field.Name switch
            {
                "id" => assignment.Id,
                "title" => assignment.Title,
                "description" => assignment.Description,
                "dueDate" => assignment.DueDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                "isOpen" => assignment.IsOpen,
                "submissionCount" => assignment.Submissions.Count,
                "maxPoints" => assignment.MaxPoints,
                "submissions" => assignment.Submissions.Select(s => ShapeSubmission(s, field.Selection!)).ToArray(),
                _ => throw new InvalidOperationException("Truong chua duoc kiem tra.")
            };
        return shaped;
    }

    private static Dictionary<string, object?> ShapeSubmission(Submission submission, IReadOnlyList<Field> fields)
    {
        var shaped = new Dictionary<string, object?>();
        foreach (var field in fields)
            shaped[field.Name] = field.Name switch
            {
                "studentCode" => submission.StudentCode,
                "status" => submission.Status,
                _ => throw new InvalidOperationException("Truong chua duoc kiem tra.")
            };
        return shaped;
    }
}
