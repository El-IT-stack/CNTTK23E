namespace Submission.GrpcApi.Services;

public sealed record GradedSubmissionEvent(
    int SubmissionId,
    int AssignmentId,
    string StudentId,
    int Score,
    string Feedback,
    string GradedAt);
