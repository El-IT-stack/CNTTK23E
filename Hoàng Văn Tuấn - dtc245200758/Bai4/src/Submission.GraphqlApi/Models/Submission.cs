namespace Submission.GraphqlApi.Models;

public sealed record Submission(
    string Id,
    string AssignmentId,
    string StudentName,
    DateTime SubmittedAt);
