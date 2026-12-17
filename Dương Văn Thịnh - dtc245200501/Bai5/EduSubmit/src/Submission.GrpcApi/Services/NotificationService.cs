using EduSubmit.Notifications;
using Grpc.Core;

namespace Submission.GrpcApi.Services;

public sealed class NotificationService(NotificationHub hub) : global::EduSubmit.Notifications.NotificationService.NotificationServiceBase
{
    public override Task<SendNotificationReply> SendNotification(SendNotificationRequest request, ServerCallContext context)
    {
        ValidateStudentId(request.StudentId);
        if (request.Kind == NotificationKind.Unspecified || !Enum.IsDefined(request.Kind))
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "A notification kind is required."));
        }
        if (string.IsNullOrWhiteSpace(request.Message))
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "A notification message is required."));
        }

        hub.Publish(new Notification
        {
            StudentId = request.StudentId.Trim(),
            Kind = request.Kind,
            Message = request.Message.Trim(),
            CreatedAt = DateTimeOffset.UtcNow.ToString("O")
        });
        return Task.FromResult(new SendNotificationReply { Accepted = true });
    }

    public override async Task WatchNotifications(WatchNotificationsRequest request, IServerStreamWriter<Notification> responseStream, ServerCallContext context)
    {
        ValidateStudentId(request.StudentId);
        var (reader, unsubscribe) = hub.Subscribe(request.StudentId.Trim());
        try
        {
            await foreach (var notification in reader.ReadAllAsync(context.CancellationToken))
            {
                await responseStream.WriteAsync(notification);
            }
        }
        catch (OperationCanceledException) when (context.CancellationToken.IsCancellationRequested)
        {
            // The client ended the stream.
        }
        finally
        {
            unsubscribe();
        }
    }

    private static void ValidateStudentId(string studentId)
    {
        if (string.IsNullOrWhiteSpace(studentId))
            throw new RpcException(new Status(StatusCode.InvalidArgument, "student_id is required."));
    }
}
