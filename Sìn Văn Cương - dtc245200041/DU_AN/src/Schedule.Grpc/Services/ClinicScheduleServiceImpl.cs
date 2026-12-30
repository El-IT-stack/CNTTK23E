using Booking.Contracts.Grpc;
using Grpc.Core;
using MySqlConnector;

namespace Schedule.Grpc.Services;

/// <summary>
/// Chương 5: Cài đặt Server Stub cho dịch vụ nội bộ ClinicScheduleService (HTTP/2 + Protobuf).
/// </summary>
public sealed class ClinicScheduleServiceImpl(
    IConfiguration configuration,
    ILogger<ClinicScheduleServiceImpl> logger)
    : ClinicScheduleService.ClinicScheduleServiceBase
{
    private string ConnectionString =>
        configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException("Thiếu DefaultConnection.");

    public override async Task<DoctorSlotsReply> GetDoctorSlots(
        DoctorSlotsRequest request,
        ServerCallContext context)
    {
        if (request.DoctorId <= 0)
            throw new RpcException(new Status(StatusCode.InvalidArgument, "DoctorId phải lớn hơn 0."));

        var ct = context.CancellationToken;
        await using var conn = new MySqlConnection(ConnectionString);
        await conn.OpenAsync(ct);

        // Lấy thông tin bác sĩ & phòng khám
        await using var docCmd = conn.CreateCommand();
        docCmd.CommandText = """
            SELECT d.DoctorId, d.FullName, d.ClinicId, c.RoomCode
            FROM Doctors d
            JOIN Clinics c ON c.ClinicId = d.ClinicId
            WHERE d.DoctorId = @did AND d.IsActive = 1
            LIMIT 1;
            """;
        docCmd.Parameters.AddWithValue("@did", request.DoctorId);

        DoctorSlotsReply reply;
        await using (var reader = await docCmd.ExecuteReaderAsync(ct))
        {
            if (!await reader.ReadAsync(ct))
                throw new RpcException(new Status(StatusCode.NotFound, "Không tìm thấy bác sĩ đang hoạt động."));

            reply = new DoctorSlotsReply
            {
                DoctorId = reader.GetInt32(0),
                DoctorName = reader.GetString(1),
                ClinicId = reader.GetInt32(2),
                RoomCode = reader.GetString(3)
            };
        }

        // Lấy danh sách khung giờ theo ngày hoặc từ hôm nay
        await using var slotCmd = conn.CreateCommand();
        var hasDate = !string.IsNullOrWhiteSpace(request.WorkingDate) && DateOnly.TryParse(request.WorkingDate, out _);
        slotCmd.CommandText = hasDate
            ? """
              SELECT SlotId, DoctorId, WorkingDate, StartTime, EndTime, Status
              FROM DoctorSlots
              WHERE DoctorId = @did AND WorkingDate = @date
              ORDER BY WorkingDate, StartTime;
              """
            : """
              SELECT SlotId, DoctorId, WorkingDate, StartTime, EndTime, Status
              FROM DoctorSlots
              WHERE DoctorId = @did AND WorkingDate >= CURDATE()
              ORDER BY WorkingDate, StartTime;
              """;
        slotCmd.Parameters.AddWithValue("@did", request.DoctorId);
        if (hasDate) slotCmd.Parameters.AddWithValue("@date", request.WorkingDate);

        await using var sr = await slotCmd.ExecuteReaderAsync(ct);
        while (await sr.ReadAsync(ct))
        {
            reply.Slots.Add(new SlotItem
            {
                SlotId = sr.GetInt32(0),
                DoctorId = sr.GetInt32(1),
                WorkingDate = sr.GetDateOnly(2).ToString("yyyy-MM-dd"),
                StartTime = sr.GetTimeSpan(3).ToString(@"hh\:mm"),
                EndTime = sr.GetTimeSpan(4).ToString(@"hh\:mm"),
                Status = sr.GetString(5)
            });
        }

        logger.LogInformation("[Schedule.Grpc] GetDoctorSlots doctorId={DoctorId} date={Date} count={Count}",
            request.DoctorId, request.WorkingDate, reply.Slots.Count);

        return reply;
    }

    public override async Task<SlotAvailabilityReply> CheckSlotAvailability(
        SlotAvailabilityRequest request,
        ServerCallContext context)
    {
        if (request.DoctorId <= 0 || request.SlotId <= 0)
            throw new RpcException(new Status(StatusCode.InvalidArgument, "DoctorId và SlotId phải lớn hơn 0."));

        var ct = context.CancellationToken;
        await using var conn = new MySqlConnection(ConnectionString);
        await conn.OpenAsync(ct);

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT s.Status, s.WorkingDate, s.StartTime, s.EndTime, d.ClinicId, d.IsActive
            FROM DoctorSlots s
            JOIN Doctors d ON d.DoctorId = s.DoctorId
            WHERE s.SlotId = @sid AND s.DoctorId = @did
            LIMIT 1;
            """;
        cmd.Parameters.AddWithValue("@sid", request.SlotId);
        cmd.Parameters.AddWithValue("@did", request.DoctorId);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct))
            return new SlotAvailabilityReply { IsAvailable = false, Reason = "Khung giờ không tồn tại cho bác sĩ này." };

        var status = r.GetString(0);
        var date = r.GetDateOnly(1).ToString("yyyy-MM-dd");
        var start = r.GetTimeSpan(2).ToString(@"hh\:mm");
        var end = r.GetTimeSpan(3).ToString(@"hh\:mm");
        var clinicId = r.GetInt32(4);
        var doctorActive = r.GetBoolean(5);

        if (!doctorActive)
            return new SlotAvailabilityReply { IsAvailable = false, Reason = "Bác sĩ hiện tạm ngưng nhận lịch." };

        if (!string.Equals(status, "Available", StringComparison.OrdinalIgnoreCase))
            return new SlotAvailabilityReply
            {
                IsAvailable = false,
                Reason = status == "Booked" ? "Khung giờ này đã có người đặt." : "Khung giờ hiện đang bị khóa.",
                ClinicId = clinicId,
                WorkingDate = date,
                StartTime = start,
                EndTime = end
            };

        return new SlotAvailabilityReply
        {
            IsAvailable = true,
            Reason = "OK",
            ClinicId = clinicId,
            WorkingDate = date,
            StartTime = start,
            EndTime = end
        };
    }
}
