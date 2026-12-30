using System.Text;
using Booking.Contracts.Messaging;
using Microsoft.Extensions.Options;
using MySqlConnector;
using RabbitMQ.Client;

namespace Booking.Api.Background;

public sealed class OutboxState
{
    public bool RabbitMqConnected { get; set; }
    public long PublishedCount { get; set; }
    public string? LastError { get; set; }
}

/// <summary>
/// Chương 6, 7 &amp; 8: Transactional Outbox Dispatcher.
/// Đọc các message Pending từ MySQL và đẩy sang RabbitMQ Queue/Topic Exchange
/// kèm retry có giới hạn, Exponential Backoff và Jitter.
/// </summary>
public sealed class OutboxDispatcher(
    IConfiguration configuration,
    IOptions<RabbitMqOptions> rabbitOptions,
    OutboxState state,
    ILogger<OutboxDispatcher> logger)
    : BackgroundService
{
    private readonly RabbitMqOptions _opt = rabbitOptions.Value;

    private string ConnectionString =>
        configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException("Thiếu DefaultConnection.");

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var factory = RabbitMqTopology.CreateFactory(_opt);

        while (!stoppingToken.IsCancellationRequested)
        {
            IConnection? conn = null;
            IChannel? channel = null;

            try
            {
                conn = await factory.CreateConnectionAsync(stoppingToken);
                channel = await conn.CreateChannelAsync(cancellationToken: stoppingToken);
                await RabbitMqTopology.DeclareJobTopologyAsync(channel, stoppingToken);
                await RabbitMqTopology.DeclareEventTopologyAsync(channel, stoppingToken);

                state.RabbitMqConnected = true;
                state.LastError = null;
                logger.LogInformation("[OutboxDispatcher] Đã kết nối RabbitMQ {Host}:{Port}", _opt.HostName, _opt.Port);

                while (!stoppingToken.IsCancellationRequested && conn.IsOpen && channel.IsOpen)
                {
                    var sent = await DispatchPendingBatchAsync(channel, stoppingToken);
                    await Task.Delay(sent > 0 ? 150 : 800, stoppingToken);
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
                logger.LogWarning(ex, "[OutboxDispatcher] RabbitMQ tạm thời không khả dụng, thử lại sau 5s.");
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
            finally
            {
                state.RabbitMqConnected = false;
                if (channel is not null) await channel.DisposeAsync();
                if (conn is not null) await conn.DisposeAsync();
            }
        }
    }

    private async Task<int> DispatchPendingBatchAsync(IChannel channel, CancellationToken ct)
    {
        var batch = new List<(string Id, string Dest, string RoutingKey, string EventType, string Payload, string CorrelationId, int Retries)>();

        await using var db = new MySqlConnection(ConnectionString);
        await db.OpenAsync(ct);

        await using (var cmd = new MySqlCommand("""
            SELECT OutboxId, Destination, RoutingKey, EventType, Payload, CorrelationId, RetryCount
            FROM OutboxMessages
            WHERE Status = 'Pending' AND NextAttemptAt <= CURRENT_TIMESTAMP(3)
            ORDER BY CreatedAt ASC
            LIMIT 20;
            """, db))
        {
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                batch.Add((r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetString(5), r.GetInt32(6)));
            }
        }

        foreach (var msg in batch)
        {
            try
            {
                var body = Encoding.UTF8.GetBytes(msg.Payload);
                var props = new BasicProperties
                {
                    Persistent = true,
                    MessageId = msg.Id,
                    CorrelationId = msg.CorrelationId,
                    ContentType = "application/json",
                    Type = msg.EventType
                };

                await channel.BasicPublishAsync(
                    exchange: msg.Dest,
                    routingKey: msg.RoutingKey,
                    mandatory: false,
                    basicProperties: props,
                    body: body,
                    cancellationToken: ct);

                await using var ok = new MySqlCommand("""
                    UPDATE OutboxMessages
                    SET Status = 'Published', PublishedAt = CURRENT_TIMESTAMP(3), LastError = NULL
                    WHERE OutboxId = @id;
                    """, db);
                ok.Parameters.AddWithValue("@id", msg.Id);
                await ok.ExecuteNonQueryAsync(ct);

                state.PublishedCount++;
                logger.LogInformation("[OutboxDispatcher] Published {EventType} id={Id} corr={Corr}", msg.EventType, msg.Id, msg.CorrelationId);
            }
            catch (Exception ex)
            {
                var nextRetry = msg.Retries + 1;
                var failed = nextRetry >= _opt.MaxRetries;
                var backoffSec = Math.Pow(2, nextRetry) + Random.Shared.NextDouble();

                await using var fail = new MySqlCommand("""
                    UPDATE OutboxMessages
                    SET RetryCount = @rc,
                        Status = @st,
                        NextAttemptAt = DATE_ADD(CURRENT_TIMESTAMP(3), INTERVAL @sec SECOND),
                        LastError = @err
                    WHERE OutboxId = @id;
                    """, db);
                fail.Parameters.AddWithValue("@rc", nextRetry);
                fail.Parameters.AddWithValue("@st", failed ? "Failed" : "Pending");
                fail.Parameters.AddWithValue("@sec", (int)Math.Ceiling(backoffSec));
                fail.Parameters.AddWithValue("@err", ex.Message.Length > 480 ? ex.Message[..480] : ex.Message);
                fail.Parameters.AddWithValue("@id", msg.Id);
                await fail.ExecuteNonQueryAsync(ct);
            }
        }

        return batch.Count;
    }
}
