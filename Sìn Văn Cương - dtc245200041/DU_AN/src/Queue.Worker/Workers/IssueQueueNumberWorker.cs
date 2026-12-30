using System.Text;
using System.Text.Json;
using Booking.Contracts;
using Booking.Contracts.Messaging;
using Microsoft.Extensions.Options;
using MySqlConnector;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Queue.Worker.Workers;

public sealed class WorkerRuntimeState
{
    public bool RabbitMqConnected { get; set; }
    public long ProcessedCount { get; set; }
    public long FailedCount { get; set; }
    public DateTimeOffset? LastMessageAt { get; set; }
    public string? LastError { get; set; }
}

/// <summary>
/// Chương 6 &amp; 7: Worker tiêu thụ job appointments.issue-number, cấp số nguyên tử trong transaction MySQL,
/// ghi Outbox sự kiện queue.ticket.issued và phát lên RabbitMQ Topic Exchange clinic.queue.events.
/// </summary>
public sealed class IssueQueueNumberWorker(
    IConfiguration configuration,
    IOptions<RabbitMqOptions> rabbitOptions,
    WorkerRuntimeState state,
    ILogger<IssueQueueNumberWorker> logger)
    : BackgroundService
{
    private const string ConsumerName = "Queue.Worker.IssueNumber";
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

                await RabbitMqTopology.DeclareJobTopologyAsync(channel, stoppingToken);
                await RabbitMqTopology.DeclareEventTopologyAsync(channel, stoppingToken);
                await channel.BasicQosAsync(0, _opt.PrefetchCount, false, stoppingToken);

                state.RabbitMqConnected = true;
                state.LastError = null;
                logger.LogInformation("[Queue.Worker] Đã kết nối RabbitMQ {Host}:{Port}, lắng nghe {Queue}",
                    _opt.HostName, _opt.Port, RabbitMqTopology.IssueNumberQueue);

                var consumer = new AsyncEventingBasicConsumer(channel);
                consumer.ReceivedAsync += async (_, ea) =>
                {
                    await HandleMessageAsync(channel, ea, stoppingToken);
                };

                await channel.BasicConsumeAsync(
                    queue: RabbitMqTopology.IssueNumberQueue,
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
                logger.LogWarning(ex, "[Queue.Worker] Mất kết nối RabbitMQ, thử lại sau 5 giây...");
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

    private async Task HandleMessageAsync(IChannel channel, BasicDeliverEventArgs ea, CancellationToken ct)
    {
        var rawJson = Encoding.UTF8.GetString(ea.Body.ToArray());
        IssueQueueNumberJob? job;
        try
        {
            job = JsonSerializer.Deserialize<IssueQueueNumberJob>(rawJson);
            if (job is null || string.IsNullOrWhiteSpace(job.MessageId) || job.AppointmentId == Guid.Empty)
                throw new JsonException("Payload job không hợp lệ hoặc thiếu trường bắt buộc.");
        }
        catch (Exception ex)
        {
            state.FailedCount++;
            logger.LogError(ex, "[Queue.Worker] Message không hợp lệ -> chuyển thẳng vào DLQ.");
            await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false, cancellationToken: ct);
            return;
        }

        try
        {
            var issuedEvent = await ProcessJobTransactionAsync(job, ct);

            // Chương 7: Phát sự kiện queue.ticket.issued lên Topic Exchange (nếu vừa cấp mới)
            if (issuedEvent is not null)
            {
                var body = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(issuedEvent));
                var props = new BasicProperties
                {
                    Persistent = true,
                    MessageId = issuedEvent.EventId,
                    CorrelationId = issuedEvent.CorrelationId,
                    ContentType = "application/json",
                    Type = issuedEvent.EventType
                };

                try
                {
                    await channel.BasicPublishAsync(
                        exchange: RabbitMqTopology.QueueEventsExchange,
                        routingKey: RabbitMqTopology.RoutingKeys.TicketIssued,
                        mandatory: false,
                        basicProperties: props,
                        body: body,
                        cancellationToken: ct);

                    await MarkOutboxPublishedAsync(issuedEvent.EventId, ct);
                }
                catch (Exception pubEx)
                {
                    // Event vẫn nằm an toàn trong OutboxMessages để OutboxDispatcher gửi lại!
                    logger.LogWarning(pubEx, "[Queue.Worker] Chưa publish ngay được event {EventId}, OutboxDispatcher sẽ gửi lại.",
                        issuedEvent.EventId);
                }
            }

            // Chỉ ACK sau khi đã lưu bền vững vào MySQL!
            await channel.BasicAckAsync(ea.DeliveryTag, multiple: false, cancellationToken: ct);
            state.ProcessedCount++;
            state.LastMessageAt = DateTimeOffset.UtcNow;
        }
        catch (InvalidOperationException bizEx)
        {
            state.FailedCount++;
            logger.LogError(bizEx, "[Queue.Worker] Lỗi dữ liệu nghiệp vụ cho Appointment={AppointmentId} -> DLQ.", job.AppointmentId);
            await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false, cancellationToken: ct);
        }
        catch (Exception ex)
        {
            state.FailedCount++;
            state.LastError = ex.Message;
            var retries = GetRetryCount(ea.BasicProperties);
            if (retries < _opt.MaxRetries)
            {
                logger.LogWarning(ex, "[Queue.Worker] Lỗi tạm thời Appointment={AppointmentId}, retry {Retry}/{Max}.",
                    job.AppointmentId, retries + 1, _opt.MaxRetries);
                var retryProps = new BasicProperties
                {
                    Persistent = true,
                    MessageId = job.MessageId,
                    CorrelationId = job.CorrelationId,
                    ContentType = "application/json",
                    Headers = new Dictionary<string, object?> { ["x-retry-count"] = retries + 1 }
                };
                await channel.BasicPublishAsync(
                    exchange: RabbitMqTopology.IssueNumberDlx,
                    routingKey: RabbitMqTopology.IssueNumberRetryRoutingKey,
                    mandatory: false,
                    basicProperties: retryProps,
                    body: ea.Body,
                    cancellationToken: ct);
                await channel.BasicAckAsync(ea.DeliveryTag, multiple: false, cancellationToken: ct);
            }
            else
            {
                logger.LogError(ex, "[Queue.Worker] Vượt quá {Max} lần retry cho Appointment={AppointmentId} -> chuyển DLQ.",
                    _opt.MaxRetries, job.AppointmentId);
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false, cancellationToken: ct);
            }
        }
    }

    private async Task<QueueDomainEvent?> ProcessJobTransactionAsync(IssueQueueNumberJob job, CancellationToken ct)
    {
        await using var conn = new MySqlConnection(ConnectionString);
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        try
        {
            // 1. Idempotency: kiểm tra ProcessedMessages
            await using (var idem = conn.CreateCommand())
            {
                idem.Transaction = tx;
                idem.CommandText = """
                    INSERT IGNORE INTO ProcessedMessages (ConsumerName, MessageId)
                    VALUES (@consumer, @msgId);
                    """;
                idem.Parameters.AddWithValue("@consumer", ConsumerName);
                idem.Parameters.AddWithValue("@msgId", job.MessageId);
                var inserted = await idem.ExecuteNonQueryAsync(ct);
                if (inserted == 0)
                {
                    await tx.CommitAsync(ct);
                    logger.LogInformation("[Queue.Worker] Bỏ qua message trùng lặp MessageId={MessageId}", job.MessageId);
                    return null;
                }
            }

            // 2. Khóa & kiểm tra trạng thái lịch hẹn
            string appointmentStatus;
            Guid patientId;
            int doctorId;
            int clinicId;
            string queueDate;

            await using (var appCmd = conn.CreateCommand())
            {
                appCmd.Transaction = tx;
                appCmd.CommandText = """
                    SELECT Status, PatientId, DoctorId, ClinicId, AppointmentDate
                    FROM Appointments
                    WHERE AppointmentId = @aid
                    FOR UPDATE;
                    """;
                appCmd.Parameters.AddWithValue("@aid", job.AppointmentId.ToString());
                await using var r = await appCmd.ExecuteReaderAsync(ct);
                if (!await r.ReadAsync(ct))
                    throw new InvalidOperationException($"Không tìm thấy lịch hẹn {job.AppointmentId}.");

                appointmentStatus = r.GetString(0);
                patientId = Guid.Parse(r.GetString(1));
                doctorId = r.GetInt32(2);
                clinicId = r.GetInt32(3);
                queueDate = r.GetDateOnly(4).ToString("yyyy-MM-dd");
            }

            // Không cấp số cho lịch hẹn đã hủy hoặc đã hoàn thành
            if (appointmentStatus is "Cancelled" or "Completed")
            {
                await tx.CommitAsync(ct);
                logger.LogInformation("[Queue.Worker] Lịch hẹn {AppointmentId} đang ở trạng thái {Status}, bỏ qua cấp số.",
                    job.AppointmentId, appointmentStatus);
                return null;
            }

            // 3. Không tạo nhiều QueueTicket cho cùng 1 AppointmentId
            await using (var existCmd = conn.CreateCommand())
            {
                existCmd.Transaction = tx;
                existCmd.CommandText = "SELECT COUNT(1) FROM QueueTickets WHERE AppointmentId = @aid;";
                existCmd.Parameters.AddWithValue("@aid", job.AppointmentId.ToString());
                if (Convert.ToInt64(await existCmd.ExecuteScalarAsync(ct)) > 0)
                {
                    await tx.CommitAsync(ct);
                    return null;
                }
            }

            // 4. Tăng số thứ tự nguyên tử theo bác sĩ + ngày (không bao giờ trùng số dù nhiều Worker chạy song song!)
            int ticketNumber;
            await using (var cntCmd = conn.CreateCommand())
            {
                cntCmd.Transaction = tx;
                cntCmd.CommandText = """
                    INSERT INTO QueueCounters (DoctorId, QueueDate, LastIssuedNumber, CurrentServingNumber)
                    VALUES (@did, @date, LAST_INSERT_ID(1), 0)
                    ON DUPLICATE KEY UPDATE LastIssuedNumber = LAST_INSERT_ID(LastIssuedNumber + 1);
                    SELECT LAST_INSERT_ID();
                    """;
                cntCmd.Parameters.AddWithValue("@did", doctorId);
                cntCmd.Parameters.AddWithValue("@date", queueDate);
                ticketNumber = Convert.ToInt32(await cntCmd.ExecuteScalarAsync(ct));
            }

            string prefix = "A";
            await using (var prefCmd = conn.CreateCommand())
            {
                prefCmd.Transaction = tx;
                prefCmd.CommandText = "SELECT TicketPrefix FROM Doctors WHERE DoctorId = @did LIMIT 1;";
                prefCmd.Parameters.AddWithValue("@did", doctorId);
                prefix = Convert.ToString(await prefCmd.ExecuteScalarAsync(ct)) ?? "A";
            }

            var ticketId = Guid.NewGuid();
            var ticketCode = $"{prefix}-{ticketNumber:D3}";

            // 5. Lưu QueueTicket & cập nhật Appointment = Queued
            await using (var insTicket = conn.CreateCommand())
            {
                insTicket.Transaction = tx;
                insTicket.CommandText = """
                    INSERT INTO QueueTickets (TicketId, AppointmentId, DoctorId, ClinicId, QueueDate, TicketNumber, TicketCode, Status)
                    VALUES (@tid, @aid, @did, @cid, @date, @num, @code, 'Waiting');
                    """;
                insTicket.Parameters.AddWithValue("@tid", ticketId.ToString());
                insTicket.Parameters.AddWithValue("@aid", job.AppointmentId.ToString());
                insTicket.Parameters.AddWithValue("@did", doctorId);
                insTicket.Parameters.AddWithValue("@cid", clinicId);
                insTicket.Parameters.AddWithValue("@date", queueDate);
                insTicket.Parameters.AddWithValue("@num", ticketNumber);
                insTicket.Parameters.AddWithValue("@code", ticketCode);
                await insTicket.ExecuteNonQueryAsync(ct);
            }

            await using (var updApp = conn.CreateCommand())
            {
                updApp.Transaction = tx;
                updApp.CommandText = "UPDATE Appointments SET Status = 'Queued' WHERE AppointmentId = @aid;";
                updApp.Parameters.AddWithValue("@aid", job.AppointmentId.ToString());
                await updApp.ExecuteNonQueryAsync(ct);
            }

            // 6. Ghi Transactional Outbox sự kiện QueueTicketIssued
            var eventId = Guid.NewGuid().ToString();
            var domainEvent = new QueueDomainEvent(
                EventId: eventId,
                EventType: RabbitMqTopology.RoutingKeys.TicketIssued,
                Version: "1.0",
                OccurredAt: DateTimeOffset.UtcNow,
                CorrelationId: job.CorrelationId,
                AppointmentId: job.AppointmentId,
                TicketId: ticketId,
                PatientId: patientId,
                DoctorId: doctorId,
                ClinicId: clinicId,
                TicketNumber: ticketNumber,
                TicketCode: ticketCode,
                CurrentServingNumber: null,
                Status: "Queued",
                Summary: $"Đã cấp số thứ tự {ticketCode}");

            await using (var outboxCmd = conn.CreateCommand())
            {
                outboxCmd.Transaction = tx;
                outboxCmd.CommandText = """
                    INSERT INTO OutboxMessages
                        (OutboxId, MessageKind, Destination, RoutingKey, EventType, Payload, CorrelationId, AppointmentId, Status)
                    VALUES
                        (@oid, 'Event', @dest, @rk, @et, @payload, @cid, @aid, 'Pending');
                    """;
                outboxCmd.Parameters.AddWithValue("@oid", eventId);
                outboxCmd.Parameters.AddWithValue("@dest", RabbitMqTopology.QueueEventsExchange);
                outboxCmd.Parameters.AddWithValue("@rk", RabbitMqTopology.RoutingKeys.TicketIssued);
                outboxCmd.Parameters.AddWithValue("@et", RabbitMqTopology.RoutingKeys.TicketIssued);
                outboxCmd.Parameters.AddWithValue("@payload", JsonSerializer.Serialize(domainEvent));
                outboxCmd.Parameters.AddWithValue("@cid", job.CorrelationId);
                outboxCmd.Parameters.AddWithValue("@aid", job.AppointmentId.ToString());
                await outboxCmd.ExecuteNonQueryAsync(ct);
            }

            await tx.CommitAsync(ct);

            logger.LogInformation(
                "[Queue.Worker] Đã cấp số {TicketCode} cho Appointment={AppointmentId} Doctor={DoctorId} CorrelationId={CorrelationId}",
                ticketCode, job.AppointmentId, doctorId, job.CorrelationId);

            return domainEvent;
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }

    private async Task MarkOutboxPublishedAsync(string outboxId, CancellationToken ct)
    {
        await using var conn = new MySqlConnection(ConnectionString);
        await conn.OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE OutboxMessages SET Status = 'Published', PublishedAt = CURRENT_TIMESTAMP(3) WHERE OutboxId = @id;";
        cmd.Parameters.AddWithValue("@id", outboxId);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static int GetRetryCount(IReadOnlyBasicProperties props)
    {
        if (props.Headers is null || !props.Headers.TryGetValue("x-retry-count", out var value) || value is null)
            return 0;

        return value switch
        {
            int i => i,
            long l => (int)l,
            byte b => b,
            _ => int.TryParse(value.ToString(), out var parsed) ? parsed : 0
        };
    }
}
