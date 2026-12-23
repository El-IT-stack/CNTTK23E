namespace Submission.GraphqlApi;

public sealed record Assignment(
    int Id,
    string Title,
    string Description,
    DateOnly DueDate,
    bool IsOpen,
    List<Submission> Submissions,
    int MaxPoints);

public sealed record Submission(string StudentCode, string Status);
