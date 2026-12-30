using System.Text;
using System.Text.Json;
using Booking.Contracts;
using Booking.Contracts.Messaging;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;
using MySqlConnector;
using Notification.Api.Hubs;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Notification.Api.Workers;

public sealed class NotificationRuntimeState
{
    public bool RabbitMqConnected { get; set; }
    public long EventsDelivered { get; set; }
    public DateTimeOffset? LastEventAt { get; set; }
    public string? LastError { get; set; }
}

/// <summary>
/// Chương 7: Subscriber lắng nghe Topic Exchange clinic.queue.events trên queue riêng
/// notification.queue-events, chống xử lý trùng bằng ProcessedMessages và đẩy sự kiện qua SignalR.
/// </summary>
public sealed class QueueEventSubscriber(
    IConfiguration configuration,
    IOptions<RabbitMqOptions> rabbitOptions,
    IHubContext<QueueHub> hubContext,
    NotificationRuntimeState state,
    ILogger<QueueEventSubscriber> logger)
    : BackgroundService
{
    private const string ConsumerName = "Notification.Api.SignalR";
    private readonly RabbitMqOptions _opt = rabbitOptions.Value;

    private string ConnectionString =>
        configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException("Thiếu DefaultConnection.");

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var factory = RabbitMqTopology.CreateFactory(_opt);

        while (!stoppingToken.IsCancellationRequested)
        {
            IConnection? connection = null;
            IChannel? channel = null;

            try
            {
                connection = await factory.CreateConnectionAsync(stoppingToken);
                channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);
                await RabbitMqTopology.DeclareEventTopologyAsync(channel, stoppingToken);

                state.RabbitMqConnected = true;
                state.LastError = null;
                logger.LogInformation("[Notification.Api] Đã kết nối RabbitMQ, lắng nghe {Queue}", RabbitMqTopology.NotificationQueue);

                var consumer = new AsyncEventingBasicConsumer(channel);
                consumer.ReceivedAsync += async (_, ea) =>
                {
                    await HandleEventAsync(channel, ea, stoppingToken);
                };

                await channel.BasicConsumeAsync(
                    queue: RabbitMqTopology.NotificationQueue,
                    autoAck: false,
                    consumer: consumer,
                    cancellationToken: stoppingToken);

                while (!stoppingToken.IsCancellationRequested && connection.IsOpen && channel.IsOpen)
                {
                    await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                state.RabbitMqConnected = false;
                state.LastError = ex.Message;
                logger.LogWarning(ex, "[Notification.Api] Mất kết nối RabbitMQ, thử lại sau 5 giây...");
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
            finally
            {
                state.RabbitMqConnected = false;
                if (channel is not null) await channel.DisposeAsync();
                if (connection is not null) await connection.DisposeAsync();
            }
        }
    }

    private async Task HandleEventAsync(IChannel channel, BasicDeliverEventArgs ea, CancellationToken ct)
    {
        QueueDomainEvent? evt;
        try
        {
            evt = JsonSerializer.Deserialize<QueueDomainEvent>(Encoding.UTF8.GetString(ea.Body.ToArray()));
            if (evt is null || string.IsNullOrWhiteSpace(evt.EventId))
                throw new JsonException("Event payload không hợp lệ.");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "[Notification.Api] Sự kiện lỗi định dạng -> DLQ.");
            await channel.BasicNackAsync(ea.DeliveryTag, false, false, ct);
            return;
        }

        try
        {
            if (!await TryMarkProcessedAsync(evt.EventId, ct))
            {
                await channel.BasicAckAsync(ea.DeliveryTag, false, ct);
                return;
            }

            await PushToSignalRAsync(evt, ct);

            await channel.BasicAckAsync(ea.DeliveryTag, false, ct);
            state.EventsDelivered++;
            state.LastEventAt = DateTimeOffset.UtcNow;

            logger.LogInformation(
                "[Notification.Api] Đã đẩy SignalR event={EventType} doctor={DoctorId} appointment={AppointmentId} correlationId={CorrelationId}",
                evt.EventType, evt.DoctorId, evt.AppointmentId, evt.CorrelationId);
        }
        catch (Exception ex)
        {
            state.LastError = ex.Message;
            logger.LogError(ex, "[Notification.Api] Lỗi khi đẩy event {EventId}", evt.EventId);
            await channel.BasicNackAsync(ea.DeliveryTag, false, requeue: true, ct);
            await Task.Delay(1000, ct);
        }
    }

    private async Task<bool> TryMarkProcessedAsync(string eventId, CancellationToken ct)
    {
        await using var conn = new MySqlConnection(ConnectionString);
        await conn.OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "INSERT IGNORE INTO ProcessedMessages (ConsumerName, MessageId) VALUES (@c, @m);";
        cmd.Parameters.AddWithValue("@c", ConsumerName);
        cmd.Parameters.AddWithValue("@m", eventId);
        return await cmd.ExecuteNonQueryAsync(ct) > 0;
    }

    private async Task PushToSignalRAsync(QueueDomainEvent evt, CancellationToken ct)
    {
        var doctorGroup = hubContext.Clients.Group(QueueGroups.ForDoctor(evt.DoctorId));
        var clinicGroup = hubContext.Clients.Group(QueueGroups.ForClinic(evt.ClinicId));
        var appointmentGroup = hubContext.Clients.Group(QueueGroups.ForAppointment(evt.AppointmentId));

        switch (evt.EventType)
        {
            case RabbitMqTopology.RoutingKeys.TicketIssued:
                await appointmentGroup.SendAsync("QueueTicketIssued", evt, ct);
                if (evt.PatientId.HasValue)
                    await hubContext.Clients.Group(QueueGroups.ForPatient(evt.PatientId.Value)).SendAsync("QueueTicketIssued", evt, ct);
                await doctorGroup.SendAsync("QueueUpdated", evt, ct);
                await clinicGroup.SendAsync("QueueUpdated", evt, ct);
                break;

            case RabbitMqTopology.RoutingKeys.TurnCalled:
                await appointmentGroup.SendAsync("QueueTurnCalled", evt, ct);
                if (evt.PatientId.HasValue)
                    await hubContext.Clients.Group(QueueGroups.ForPatient(evt.PatientId.Value)).SendAsync("QueueTurnCalled", evt, ct);
                await doctorGroup.SendAsync("NowServingChanged", evt, ct);
                await doctorGroup.SendAsync("QueuePositionChanged", evt, ct);
                await doctorGroup.SendAsync("QueueUpdated", evt, ct);
                await clinicGroup.SendAsync("NowServingChanged", evt, ct);
                break;

            case RabbitMqTopology.RoutingKeys.AppointmentCancelled:
                await appointmentGroup.SendAsync("AppointmentCancelled", evt, ct);
                if (evt.PatientId.HasValue)
                    await hubContext.Clients.Group(QueueGroups.ForPatient(evt.PatientId.Value)).SendAsync("AppointmentCancelled", evt, ct);
                await doctorGroup.SendAsync("QueueUpdated", evt, ct);
                await doctorGroup.SendAsync("QueuePositionChanged", evt, ct);
                await clinicGroup.SendAsync("QueueUpdated", evt, ct);
                break;

            default:
                await appointmentGroup.SendAsync("QueueUpdated", evt, ct);
                await doctorGroup.SendAsync("QueueUpdated", evt, ct);
                await clinicGroup.SendAsync("QueueUpdated", evt, ct);
                break;
        }
    }
}
