using System.Text.RegularExpressions;

// Bo thuc thi thu gon theo bai giang, khong phai parser GraphQL day du.
public sealed class SimpleGraphqlExecutor(List<Assignment> items)
{
    private static readonly string[] SupportedFields = ["id", "title", "description", "dueDate", "isOpen", "submissionCount", "maxPoints"];

    public GraphqlResponse Execute(string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
            return GraphqlResponse.FromError("Truy van GraphQL khong duoc rong.");
        if (query.Length > 10000)
            return GraphqlResponse.FromError("Truy van vuot gioi han 10000 ky tu.");
        var fields = ParseFields(query);
        if (fields.Count == 0)
            return GraphqlResponse.FromError("Truy van can co dang: query { assignments { id title } }.");
        var unsupported = fields.Except(SupportedFields, StringComparer.Ordinal).ToArray();
        if (unsupported.Length > 0)
            return GraphqlResponse.FromError($"Truong khong ho tro: {string.Join(", ", unsupported)}.");
        return GraphqlResponse.FromData(new() { ["assignments"] = items.Select(item => Shape(item, fields)).ToArray() });
    }

    private static List<string> ParseFields(string query)
    {
        var normalized = Regex.Replace(query, @"\s+", " ");
        var match = Regex.Match(normalized,
            @"assignments\s*\{\s*(?<fields>[A-Za-z\s]+?)\s*\}", RegexOptions.IgnoreCase);
        return !match.Success ? [] : match.Groups["fields"].Value
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.Ordinal).ToList();
    }

    private static Dictionary<string, object?> Shape(Assignment item, IReadOnlyList<string> fields)
    {
        var shaped = new Dictionary<string, object?>();
        foreach (var field in fields)
            shaped[field] = field switch
            {
                "id" => item.Id,
                "title" => item.Title,
                "description" => item.Description,
                "dueDate" => item.DueDate.ToString("yyyy-MM-dd"),
                "isOpen" => item.IsOpen,
                "submissionCount" => item.Submissions.Count,
                "maxPoints" => item.MaxPoints,
                _ => null
            };
        return shaped;
    }
}
