using System.Collections.Concurrent;
using EduSubmit.Contracts;
using Submission.Api.Models;

namespace Submission.Api.Services;

public sealed class SubmissionStore
{
    private readonly ConcurrentDictionary<Guid, SubmissionStatusResponse> submissions = new();

    public void Add(SubmissionStatusResponse submission)
    {
        if (!submissions.TryAdd(submission.SubmissionId, submission))
        {
            throw new InvalidOperationException(
                $"Submission {submission.SubmissionId} already exists.");
        }
    }

    public SubmissionStatusResponse? Get(Guid submissionId) =>
        submissions.TryGetValue(submissionId, out var submission) ? submission : null;

    public void Remove(Guid submissionId) => submissions.TryRemove(submissionId, out _);

    public bool MarkGraded(GradingResult result)
    {
        while (submissions.TryGetValue(result.SubmissionId, out var current))
        {
            var updated = current with
            {
                Status = "Graded",
                Score = result.Score,
                Feedback = result.Feedback,
                GradedAtUtc = result.GradedAtUtc
            };

            if (submissions.TryUpdate(result.SubmissionId, updated, current))
            {
                return true;
            }
        }

        return false;
    }
}
