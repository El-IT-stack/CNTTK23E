internal sealed record Assignment(
    int Id,
    string Title,
    string Description,
    DateOnly DueDate,
    bool IsOpen,
    int MaxPoints,
    List<Submission> Submissions);

internal sealed record Submission(
    string StudentCode,
    string Status);

internal static class AssignmentData
{
    internal static readonly IReadOnlyList<Assignment> Assignments =
    [
        new(
            1,
            "Bai tap REST API",
            "Xay dung dich vu REST va may khach goi API.",
            new DateOnly(2026, 3, 15),
            true,
            10,
            [new("DTC245200001", "received"), new("DTC245200002", "graded")]),
        new(
            2,
            "Bai tap SignalR",
            "Xay dung ung dung cap nhat thoi gian thuc voi SignalR.",
            new DateOnly(2026, 3, 22),
            true,
            10,
            [new("DTC245200003", "processing")]),
        new(
            3,
            "Bai tap GraphQL",
            "Thiet ke truy van GraphQL cho he thong nop bai.",
            new DateOnly(2026, 3, 29),
            false,
            20,
            [])
    ];
}
