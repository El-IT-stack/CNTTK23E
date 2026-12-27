using Submission.Api.Models;

namespace Submission.Api.Services;

public interface ISubmissionService
{
    Task<SubmissionAcceptedResponse> SubmitAsync(
        SubmitSubmissionRequest request,
        CancellationToken cancellationToken);

    SubmissionStatusResponse? GetStatus(Guid submissionId);
}
