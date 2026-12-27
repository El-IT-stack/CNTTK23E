namespace EduSubmit.Contracts;

public record SubmitAssignmentRequest(
    string AssignmentId,
    string StudentId,
    string? AnswerText = null,
    int Priority = 1
);

public record GradingJobMessage(
    int SubmissionId,
    string AssignmentId,
    string StudentId,
    string? AnswerText,
    DateTimeOffset SubmittedAt,
    int Priority = 1
);

public record SubmissionAcceptedResponse(
    int SubmissionId,
    string Status,
    string StatusUrl
);

public record SubmissionStatusResponse(
    int SubmissionId,
    string Status
);
