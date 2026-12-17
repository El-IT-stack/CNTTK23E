namespace Submission.Api.Services;

public sealed class QueueUnavailableException(string message, Exception innerException)
    : Exception(message, innerException);
