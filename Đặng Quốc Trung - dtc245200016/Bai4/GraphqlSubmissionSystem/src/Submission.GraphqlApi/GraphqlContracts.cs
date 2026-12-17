using System.Text.Json.Serialization;

internal sealed record GraphqlRequest(string? Query);

internal sealed record GraphqlResponse(object? Data, string[]? Errors)
{
    [JsonIgnore]
    internal bool HasErrors => Errors is { Length: > 0 };
}

internal sealed record GraphqlExecutionResult(int StatusCode, GraphqlResponse Response);
