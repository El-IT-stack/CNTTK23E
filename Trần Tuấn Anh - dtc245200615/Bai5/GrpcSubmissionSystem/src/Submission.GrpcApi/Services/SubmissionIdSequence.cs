namespace Submission.GrpcApi.Services;

public sealed class SubmissionIdSequence
{
    private int _lastIssuedId = 1000;

    public int Next() => Interlocked.Increment(ref _lastIssuedId);
}
