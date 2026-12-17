namespace Submission.GrpcApi.Services;

public sealed class RabbitMqPublishException(string message, Exception innerException)
    : Exception(message, innerException);
