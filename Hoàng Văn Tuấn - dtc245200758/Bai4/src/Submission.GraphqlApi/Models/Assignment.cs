namespace Submission.GraphqlApi.Models;

public sealed record Assignment(
    string Id,
    string Title,
    string Description,
    DateOnly DueDate,
    bool IsOpen,
    int MaxPoints);
