internal sealed record Assignment(
    int Id,
    string Title,
    string Description,
    DateOnly DueDate,
    bool IsOpen,
    List<Submission> Submissions);

internal sealed record Submission(string StudentCode, string Status);
