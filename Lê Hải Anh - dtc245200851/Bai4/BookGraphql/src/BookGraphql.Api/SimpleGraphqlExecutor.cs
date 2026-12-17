using System.Text.Json;
using System.Text.RegularExpressions;

sealed class SimpleGraphqlExecutor<T>(string root, T[] rows, Dictionary<string, Func<T, object?>> resolvers)
{
    // Bài thực hành hỗ trợ một trường gốc với danh sách trường con dạng phẳng.
    private readonly Regex syntax = new(
        @"\A\s*(?:query\s*)?\{\s*" + Regex.Escape(root) +
        @"\s*\{\s*(?<fields>[_A-Za-z][_0-9A-Za-z]*(?:[\s,]+[_A-Za-z][_0-9A-Za-z]*)*)[\s,]*\}\s*\}\s*\z",
        RegexOptions.NonBacktracking);

    public async Task<IResult> HandleAsync(HttpRequest request)
    {
        if (!request.HasJsonContentType())
            return Error("Cần gửi Content-Type: application/json.", 415);

        GraphqlRequest? body;
        try
        {
            body = await request.ReadFromJsonAsync<GraphqlRequest>(request.HttpContext.RequestAborted);
        }
        catch (JsonException)
        {
            return Error("JSON không hợp lệ. Thuộc tính query phải là chuỗi.");
        }

        if (string.IsNullOrWhiteSpace(body?.Query))
            return Error("Truy vấn GraphQL không được rỗng.");

        var match = syntax.Match(body.Query);
        if (!match.Success)
            return Error($"Truy vấn cần có dạng {{ {root} {{ id title }} }}.");

        var fields = Regex.Matches(match.Groups["fields"].Value, @"[_A-Za-z][_0-9A-Za-z]*")
            .Select(token => token.Value).Distinct().ToArray();
        var unknown = fields.Where(field => !resolvers.ContainsKey(field)).ToArray();
        if (unknown.Length > 0)
            return Error($"Trường không hỗ trợ: {string.Join(", ", unknown)}. Các trường hợp lệ: {string.Join(", ", resolvers.Keys)}.");

        var result = rows.Select(row => fields.ToDictionary(field => field, field => resolvers[field](row)));
        return Results.Ok(new { data = new Dictionary<string, object> { [root] = result } });
    }

    private static IResult Error(string message, int status = 400) =>
        Results.Json(new { errors = new[] { new { message } } }, statusCode: status);

    private sealed record GraphqlRequest(string? Query);
}
