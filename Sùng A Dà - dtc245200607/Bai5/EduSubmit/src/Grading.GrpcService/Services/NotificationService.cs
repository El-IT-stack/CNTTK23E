using EduSubmit.Grpc;
using Grpc.Core;

namespace Grading.GrpcService.Services;

public sealed class NotificationService(
    StudentEventStore<Notification> store,
    ILogger<NotificationService> logger) : EduSubmit.Grpc.NotificationService.NotificationServiceBase
{
    private static int _nextId = 1000;

    public override Task<SendNotificationReply> SendNotification(
        SendNotificationRequest request,
        ServerCallContext context)
    {
        if (string.IsNullOrWhiteSpace(request.StudentId) ||
            request.Kind == NotificationKind.Unspecified ||
            string.IsNullOrWhiteSpace(request.Message))
            throw new RpcException(new Status(StatusCode.InvalidArgument, "student_id, kind va message la bat buoc."));

        var notification = new Notification
        {
            NotificationId = Interlocked.Increment(ref _nextId),
            StudentId = request.StudentId.Trim(),
            Kind = request.Kind,
            Message = request.Message.Trim(),
            CreatedAt = DateTimeOffset.UtcNow.ToString("O")
        };
        store.Add(notification);
        logger.LogInformation("[Notification] gui {Kind} den {StudentId}", notification.Kind, notification.StudentId);
        return Task.FromResult(new SendNotificationReply { NotificationId = notification.NotificationId, Accepted = true });
    }

    public override async Task WatchNotifications(
        WatchNotificationsRequest request,
        IServerStreamWriter<Notification> responseStream,
        ServerCallContext context)
    {
        if (string.IsNullOrWhiteSpace(request.StudentId))
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Thieu student_id."));

        using var subscription = store.Subscribe(request.StudentId.Trim());
        try
        {
            await foreach (var notification in subscription.Reader.ReadAllAsync(context.CancellationToken))
                await responseStream.WriteAsync(notification);
        }
        catch (OperationCanceledException) when (context.CancellationToken.IsCancellationRequested)
        {
            logger.LogInformation("WatchNotifications stream for {StudentId} was cancelled", request.StudentId);
        }
    }
}
