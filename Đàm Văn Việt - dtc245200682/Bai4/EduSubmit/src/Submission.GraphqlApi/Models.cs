using System.Text.Json.Serialization;

record Assignment(int Id, string Title, string Description, DateOnly DueDate,
    bool IsOpen, int MaxPoints, IReadOnlyList<Submission> Submissions);
record Submission(string StudentCode, string Status);
record GraphqlRequest(string? Query);
sealed record GraphqlResponse(Dictionary<string, object?>? Data, string[]? Errors)
{
    [JsonIgnore]
    public bool HasErrors => Errors is { Length: > 0 };
    public static GraphqlResponse FromData(Dictionary<string, object?> data) => new(data, null);
    public static GraphqlResponse FromError(string message) => new(null, [message]);
}

static class EduStore
{
    public static readonly IReadOnlyList<Assignment> Assignments =
    [
        new(1, "Bai tap REST API", "Xay dung API quan ly bai tap va luot nop.",
            new(2026, 3, 15), true, 10,
            [new("SV001", "received"), new("SV002", "graded")]),
        new(2, "Bai tap SignalR", "Day trang thai cham bai ve may khach bang SignalR.",
            new(2026, 3, 22), true, 10, [new("SV001", "processing")]),
        new(3, "Bai tap GraphQL", "Truy van linh hoat cho danh sach va bang dieu khien.",
            new(2026, 3, 29), false, 20, [])
    ];
}
