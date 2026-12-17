public sealed record Assignment(int Id, string Title, string Description,
    DateOnly DueDate, bool IsOpen, List<Submission> Submissions, int MaxPoints);
public sealed record Submission(string StudentCode, string Status);
public static class AssignmentData
{
    public static List<Assignment> Create() =>
    [
        new(1, "Bai tap REST API", "Xay dung API quan ly bai tap va luot nop.",
            new(2026, 3, 15), true, [new("SV001", "received"), new("SV002", "graded")], 10),
        new(2, "Bai tap SignalR", "Thong bao trang thai cham bai theo thoi gian thuc.",
            new(2026, 3, 22), true, [new("SV001", "processing")], 10),
        new(3, "Bai tap GraphQL", "Truy van du lieu bai tap voi GraphQL.",
            new(2026, 3, 29), false, [], 20)
    ];
}
