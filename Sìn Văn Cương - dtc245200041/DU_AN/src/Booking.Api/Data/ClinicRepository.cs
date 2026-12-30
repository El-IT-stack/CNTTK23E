using System.Text.Json;
using Booking.Contracts;
using Booking.Contracts.Messaging;
using Booking.Contracts.Security;
using MySqlConnector;

namespace Booking.Api.Data;

public sealed class BusinessException(string code, string message, int statusCode = 400) : Exception(message)
{
    public string Code { get; } = code;
    public int StatusCode { get; } = statusCode;
}

/// <summary>
/// Tầng truy cập dữ liệu MySQL 8.4 (Laragon) với transaction nguyên tử, khóa dòng FOR UPDATE,
/// ràng buộc chống đặt trùng và ghi Outbox đồng thời với dữ liệu nghiệp vụ.
/// </summary>
public sealed class ClinicRepository(IConfiguration configuration)
{
    private string ConnectionString =>
        configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException("Thiếu DefaultConnection.");

    public async Task<MySqlConnection> OpenAsync(CancellationToken ct = default)
    {
        var conn = new MySqlConnection(ConnectionString);
        await conn.OpenAsync(ct);
        return conn;
    }

    // =========================================================================
    // AUTH & PATIENT
    // =========================================================================
    public async Task<AuthUserDto> RegisterPatientAsync(RegisterRequest req, CancellationToken ct)
    {
        var email = req.Email.Trim().ToLowerInvariant();
        await using var conn = await OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        await using (var chk = new MySqlCommand("SELECT COUNT(1) FROM Users WHERE Email = @e;", conn, tx))
        {
            chk.Parameters.AddWithValue("@e", email);
            if (Convert.ToInt64(await chk.ExecuteScalarAsync(ct)) > 0)
                throw new BusinessException("EMAIL_EXISTS", "Email này đã được đăng ký.", 409);
        }

        var userId = Guid.NewGuid();
        var patientId = Guid.NewGuid();

        await using (var insU = new MySqlCommand("""
            INSERT INTO Users (UserId, Email, PasswordHash, FullName, Phone, IsActive)
            VALUES (@id, @e, @h, @n, @p, 1);
            """, conn, tx))
        {
            insU.Parameters.AddWithValue("@id", userId.ToString());
            insU.Parameters.AddWithValue("@e", email);
            insU.Parameters.AddWithValue("@h", PasswordHasher.Hash(req.Password));
            insU.Parameters.AddWithValue("@n", req.FullName.Trim());
            insU.Parameters.AddWithValue("@p", req.Phone.Trim());
            await insU.ExecuteNonQueryAsync(ct);
        }

        await using (var insR = new MySqlCommand("""
            INSERT INTO UserRoles (UserId, RoleId)
            SELECT @uid, RoleId FROM Roles WHERE RoleName = 'Patient';
            """, conn, tx))
        {
            insR.Parameters.AddWithValue("@uid", userId.ToString());
            await insR.ExecuteNonQueryAsync(ct);
        }

        await using (var insP = new MySqlCommand("""
            INSERT INTO Patients (PatientId, UserId, FullName, Phone, Email, DateOfBirth, Gender)
            VALUES (@pid, @uid, @n, @p, @e, @dob, @g);
            """, conn, tx))
        {
            insP.Parameters.AddWithValue("@pid", patientId.ToString());
            insP.Parameters.AddWithValue("@uid", userId.ToString());
            insP.Parameters.AddWithValue("@n", req.FullName.Trim());
            insP.Parameters.AddWithValue("@p", req.Phone.Trim());
            insP.Parameters.AddWithValue("@e", email);
            insP.Parameters.AddWithValue("@dob", DateOnly.TryParse(req.DateOfBirth, out var dob) ? dob : DBNull.Value);
            insP.Parameters.AddWithValue("@g", string.IsNullOrWhiteSpace(req.Gender) ? "Khác" : req.Gender.Trim());
            await insP.ExecuteNonQueryAsync(ct);
        }

        await AddAuditAsync(conn, tx, userId, "REGISTER", "User", userId.ToString(), $"Đăng ký {email}", ct);
        await tx.CommitAsync(ct);

        return new AuthUserDto(userId, email, req.FullName.Trim(), req.Phone.Trim(), [AppRoles.Patient], patientId, null);
    }

    public async Task<AuthUserDto?> ValidateLoginAsync(string email, string password, CancellationToken ct)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = new MySqlCommand("""
            SELECT u.UserId, u.Email, u.PasswordHash, u.FullName, u.Phone, u.IsActive,
                   p.PatientId, d.DoctorId
            FROM Users u
            LEFT JOIN Patients p ON p.UserId = u.UserId
            LEFT JOIN Doctors d ON d.UserId = u.UserId
            WHERE u.Email = @e LIMIT 1;
            """, conn);
        cmd.Parameters.AddWithValue("@e", email.Trim().ToLowerInvariant());

        Guid userId;
        string uEmail, hash, fullName, phone;
        bool isActive;
        Guid? patientId = null;
        int? doctorId = null;

        await using (var r = await cmd.ExecuteReaderAsync(ct))
        {
            if (!await r.ReadAsync(ct)) return null;
            userId = Guid.Parse(r.GetString(0));
            uEmail = r.GetString(1);
            hash = r.GetString(2);
            fullName = r.GetString(3);
            phone = r.GetString(4);
            isActive = r.GetBoolean(5);
            if (!r.IsDBNull(6)) patientId = Guid.Parse(r.GetString(6));
            if (!r.IsDBNull(7)) doctorId = r.GetInt32(7);
        }

        if (!isActive || !PasswordHasher.Verify(password, hash)) return null;

        var roles = await GetUserRolesAsync(conn, userId, ct);
        return new AuthUserDto(userId, uEmail, fullName, phone, roles, patientId, doctorId);
    }

    public async Task<PatientProfileDto?> GetPatientProfileAsync(Guid patientId, CancellationToken ct)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = new MySqlCommand("""
            SELECT PatientId, UserId, FullName, Phone, Email, DateOfBirth, Gender
            FROM Patients WHERE PatientId = @pid LIMIT 1;
            """, conn);
        cmd.Parameters.AddWithValue("@pid", patientId.ToString());
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        return new PatientProfileDto(
            Guid.Parse(r.GetString(0)),
            r.IsDBNull(1) ? null : Guid.Parse(r.GetString(1)),
            r.GetString(2),
            r.GetString(3),
            r.GetString(4),
            r.IsDBNull(5) ? null : r.GetDateOnly(5).ToString("yyyy-MM-dd"),
            r.GetString(6));
    }

    public async Task<PatientProfileDto> UpdatePatientProfileAsync(Guid patientId, Guid userId, UpdatePatientProfileRequest req, CancellationToken ct)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = new MySqlCommand("""
            UPDATE Patients
            SET FullName = @n, Phone = @p, DateOfBirth = @dob, Gender = @g
            WHERE PatientId = @pid;
            UPDATE Users SET FullName = @n, Phone = @p WHERE UserId = @uid;
            """, conn);
        cmd.Parameters.AddWithValue("@n", req.FullName.Trim());
        cmd.Parameters.AddWithValue("@p", req.Phone.Trim());
        cmd.Parameters.AddWithValue("@dob", DateOnly.TryParse(req.DateOfBirth, out var dob) ? dob : DBNull.Value);
        cmd.Parameters.AddWithValue("@g", string.IsNullOrWhiteSpace(req.Gender) ? "Khác" : req.Gender.Trim());
        cmd.Parameters.AddWithValue("@pid", patientId.ToString());
        cmd.Parameters.AddWithValue("@uid", userId.ToString());
        await cmd.ExecuteNonQueryAsync(ct);
        return (await GetPatientProfileAsync(patientId, ct))!;
    }

    // =========================================================================
    // DANH MỤC (SPECIALTIES, CLINICS, DOCTORS, SLOTS)
    // =========================================================================
    public async Task<IReadOnlyList<SpecialtyDto>> GetSpecialtiesAsync(CancellationToken ct)
    {
        var list = new List<SpecialtyDto>();
        await using var conn = await OpenAsync(ct);
        await using var cmd = new MySqlCommand("SELECT SpecialtyId, Name, Description, IsActive FROM Specialties ORDER BY SpecialtyId;", conn);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            list.Add(new SpecialtyDto(r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetBoolean(3)));
        return list;
    }

    public async Task<IReadOnlyList<ClinicDto>> GetClinicsAsync(CancellationToken ct)
    {
        var list = new List<ClinicDto>();
        await using var conn = await OpenAsync(ct);
        await using var cmd = new MySqlCommand("SELECT ClinicId, ClinicName, RoomCode, Floor, Address, Phone, IsActive FROM Clinics ORDER BY ClinicId;", conn);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            list.Add(new ClinicDto(r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetString(5), r.GetBoolean(6)));
        return list;
    }

    public async Task<IReadOnlyList<DoctorDto>> GetDoctorsAsync(string? search, string? specialty, bool includeInactive, CancellationToken ct)
    {
        var list = new List<DoctorDto>();
        var today = DateOnly.FromDateTime(DateTime.Now).ToString("yyyy-MM-dd");
        await using var conn = await OpenAsync(ct);
        await using var cmd = new MySqlCommand("""
            SELECT d.DoctorId, d.FullName, d.SpecialtyId, s.Name, d.ClinicId, c.ClinicName, c.RoomCode, c.Floor,
                   d.Description, d.AvatarUrl, d.TicketPrefix, d.IsActive,
                   COALESCE(qc.CurrentServingNumber, 0) AS CurrentServing,
                   (SELECT COUNT(1) FROM QueueTickets qt WHERE qt.DoctorId = d.DoctorId AND qt.QueueDate = @today AND qt.Status IN ('Waiting','CheckedIn')) AS WaitingCount,
                   (SELECT COUNT(1) FROM DoctorSlots sl WHERE sl.DoctorId = d.DoctorId AND sl.WorkingDate >= @today AND sl.Status = 'Available') AS AvailSlots
            FROM Doctors d
            JOIN Specialties s ON s.SpecialtyId = d.SpecialtyId
            JOIN Clinics c ON c.ClinicId = d.ClinicId
            LEFT JOIN QueueCounters qc ON qc.DoctorId = d.DoctorId AND qc.QueueDate = @today
            WHERE (@inc = 1 OR d.IsActive = 1)
              AND (@search = '' OR d.FullName LIKE CONCAT('%', @search, '%') OR s.Name LIKE CONCAT('%', @search, '%'))
              AND (@spec = '' OR s.Name LIKE CONCAT('%', @spec, '%'))
            ORDER BY d.DoctorId;
            """, conn);
        cmd.Parameters.AddWithValue("@today", today);
        cmd.Parameters.AddWithValue("@inc", includeInactive ? 1 : 0);
        cmd.Parameters.AddWithValue("@search", search?.Trim() ?? "");
        cmd.Parameters.AddWithValue("@spec", specialty?.Trim() ?? "");

        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var prefix = r.GetString(10);
            var serving = r.GetInt32(12);
            list.Add(new DoctorDto(
                Id: r.GetInt32(0),
                FullName: r.GetString(1),
                SpecialtyId: r.GetInt32(2),
                Specialty: r.GetString(3),
                ClinicId: r.GetInt32(4),
                ClinicName: r.GetString(5),
                RoomCode: r.GetString(6),
                Floor: r.GetString(7),
                Description: r.GetString(8),
                AvatarUrl: r.GetString(9),
                TicketPrefix: prefix,
                CurrentServingNumber: serving,
                CurrentServingCode: serving > 0 ? $"{prefix}-{serving:D3}" : "—",
                WaitingCount: Convert.ToInt32(r.GetInt64(13)),
                AvailableSlotCount: Convert.ToInt32(r.GetInt64(14)),
                IsActive: r.GetBoolean(11)));
        }
        return list;
    }

    public async Task<IReadOnlyList<TimeSlotDto>> GetDoctorSlotsFromDbAsync(int doctorId, string? date, CancellationToken ct)
    {
        var list = new List<TimeSlotDto>();
        await using var conn = await OpenAsync(ct);
        var hasDate = !string.IsNullOrWhiteSpace(date) && DateOnly.TryParse(date, out _);
        await using var cmd = new MySqlCommand(hasDate
            ? """
              SELECT SlotId, DoctorId, WorkingDate, StartTime, EndTime, Status
              FROM DoctorSlots WHERE DoctorId = @did AND WorkingDate = @date ORDER BY WorkingDate, StartTime;
              """
            : """
              SELECT SlotId, DoctorId, WorkingDate, StartTime, EndTime, Status
              FROM DoctorSlots WHERE DoctorId = @did AND WorkingDate >= CURDATE() ORDER BY WorkingDate, StartTime;
              """, conn);
        cmd.Parameters.AddWithValue("@did", doctorId);
        if (hasDate) cmd.Parameters.AddWithValue("@date", date);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var start = r.GetTimeSpan(3).ToString(@"hh\:mm");
            var end = r.GetTimeSpan(4).ToString(@"hh\:mm");
            var status = r.GetString(5);
            list.Add(new TimeSlotDto(
                r.GetInt32(0), r.GetInt32(1), r.GetDateOnly(2).ToString("yyyy-MM-dd"),
                start, end, $"{start} - {end}", status, status != "Available"));
        }
        return list;
    }

    // =========================================================================
    // ĐẶT LỊCH NGUYÊN TỬ + OUTBOX JOB (Chương 2 & 6)
    // =========================================================================
    public async Task<AppointmentAcceptedResponse> CreateAppointmentAsync(
        CreateAppointmentRequest req,
        Guid? patientIdFromAuth,
        Guid? userId,
        string correlationId,
        CancellationToken ct)
    {
        await using var conn = await OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        try
        {
            // Xác định bệnh nhân (ưu tiên tài khoản đang đăng nhập; hỗ trợ guest/console client)
            Guid patientId;
            if (patientIdFromAuth.HasValue)
            {
                patientId = patientIdFromAuth.Value;
            }
            else if (!string.IsNullOrWhiteSpace(req.PatientName) && !string.IsNullOrWhiteSpace(req.PhoneNumber))
            {
                patientId = Guid.NewGuid();
                await using var insPat = new MySqlCommand("""
                    INSERT INTO Patients (PatientId, FullName, Phone, Email)
                    VALUES (@pid, @name, @phone, '');
                    """, conn, tx);
                insPat.Parameters.AddWithValue("@pid", patientId.ToString());
                insPat.Parameters.AddWithValue("@name", req.PatientName.Trim());
                insPat.Parameters.AddWithValue("@phone", req.PhoneNumber.Trim());
                await insPat.ExecuteNonQueryAsync(ct);
            }
            else
            {
                throw new BusinessException("INVALID_PATIENT", "Vui lòng đăng nhập hoặc cung cấp tên và số điện thoại bệnh nhân.", 400);
            }

            // Khóa dòng slot để chống đặt trùng khi nhiều request đến cùng lúc
            int clinicId;
            DateOnly workingDate;
            string slotStatus;

            await using (var lockSlot = new MySqlCommand("""
                SELECT s.Status, s.WorkingDate, d.ClinicId, d.IsActive
                FROM DoctorSlots s
                JOIN Doctors d ON d.DoctorId = s.DoctorId
                WHERE s.SlotId = @sid AND s.DoctorId = @did
                FOR UPDATE;
                """, conn, tx))
            {
                lockSlot.Parameters.AddWithValue("@sid", req.SlotId);
                lockSlot.Parameters.AddWithValue("@did", req.DoctorId);
                await using var r = await lockSlot.ExecuteReaderAsync(ct);
                if (!await r.ReadAsync(ct))
                    throw new BusinessException("SLOT_NOT_FOUND", "Khung giờ không tồn tại cho bác sĩ đã chọn.", 404);

                slotStatus = r.GetString(0);
                workingDate = r.GetDateOnly(1);
                clinicId = r.GetInt32(2);
                if (!r.GetBoolean(3))
                    throw new BusinessException("DOCTOR_INACTIVE", "Bác sĩ hiện tạm ngưng nhận lịch khám.", 400);
            }

            if (slotStatus != "Available")
                throw new BusinessException("SLOT_ALREADY_BOOKED", "Khung giờ này đã có người đặt. Vui lòng chọn giờ khác.", 409);

            // Đánh dấu slot đã đặt
            await using (var updSlot = new MySqlCommand("UPDATE DoctorSlots SET Status = 'Booked' WHERE SlotId = @sid;", conn, tx))
            {
                updSlot.Parameters.AddWithValue("@sid", req.SlotId);
                await updSlot.ExecuteNonQueryAsync(ct);
            }

            // Tạo Appointment với trạng thái PendingQueue
            var appointmentId = Guid.NewGuid();
            var queueDate = workingDate.ToString("yyyy-MM-dd");

            await using (var insApp = new MySqlCommand("""
                INSERT INTO Appointments (AppointmentId, PatientId, DoctorId, ClinicId, SlotId, AppointmentDate, Reason, Status)
                VALUES (@aid, @pid, @did, @cid, @sid, @date, @reason, 'PendingQueue');
                """, conn, tx))
            {
                insApp.Parameters.AddWithValue("@aid", appointmentId.ToString());
                insApp.Parameters.AddWithValue("@pid", patientId.ToString());
                insApp.Parameters.AddWithValue("@did", req.DoctorId);
                insApp.Parameters.AddWithValue("@cid", clinicId);
                insApp.Parameters.AddWithValue("@sid", req.SlotId);
                insApp.Parameters.AddWithValue("@date", queueDate);
                insApp.Parameters.AddWithValue("@reason", (req.Reason ?? "").Trim());
                await insApp.ExecuteNonQueryAsync(ct);
            }

            // Ghi Job cấp số vào OutboxMessages (Transactional Outbox!)
            var messageId = Guid.NewGuid().ToString();
            var job = new IssueQueueNumberJob(
                MessageId: messageId,
                AppointmentId: appointmentId,
                PatientId: patientId,
                DoctorId: req.DoctorId,
                ClinicId: clinicId,
                QueueDate: queueDate,
                RequestedAt: DateTimeOffset.UtcNow,
                CorrelationId: correlationId);

            await using (var outbox = new MySqlCommand("""
                INSERT INTO OutboxMessages
                    (OutboxId, MessageKind, Destination, RoutingKey, EventType, Payload, CorrelationId, AppointmentId, Status)
                VALUES
                    (@oid, 'Job', @dest, @rk, 'appointments.issue-number', @payload, @corr, @aid, 'Pending');
                """, conn, tx))
            {
                outbox.Parameters.AddWithValue("@oid", messageId);
                outbox.Parameters.AddWithValue("@dest", "");
                outbox.Parameters.AddWithValue("@rk", RabbitMqTopology.IssueNumberQueue);
                outbox.Parameters.AddWithValue("@payload", JsonSerializer.Serialize(job));
                outbox.Parameters.AddWithValue("@corr", correlationId);
                outbox.Parameters.AddWithValue("@aid", appointmentId.ToString());
                await outbox.ExecuteNonQueryAsync(ct);
            }

            await AddAuditAsync(conn, tx, userId, "CREATE_APPOINTMENT", "Appointment", appointmentId.ToString(),
                $"Doctor={req.DoctorId}, Slot={req.SlotId}, Corr={correlationId}", ct);

            await tx.CommitAsync(ct);

            var dto = (await GetAppointmentByIdAsync(appointmentId, ct))!;
            return new AppointmentAcceptedResponse(appointmentId, dto.Status, $"/appointments/{appointmentId}", correlationId, dto);
        }
        catch (MySqlException ex) when (ex.Number == 1062)
        {
            await tx.RollbackAsync(ct);
            throw new BusinessException("SLOT_ALREADY_BOOKED", "Khung giờ này vừa được bệnh nhân khác đặt. Vui lòng chọn giờ khác.", 409);
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }

    public async Task<AppointmentDto?> GetAppointmentByIdAsync(Guid id, CancellationToken ct)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = new MySqlCommand("""
            SELECT a.AppointmentId, a.PatientId, p.FullName, p.Phone,
                   a.DoctorId, d.FullName, s.Name, a.ClinicId, c.ClinicName, c.RoomCode, c.Floor,
                   a.SlotId, a.AppointmentDate, sl.StartTime, sl.EndTime, a.Reason,
                   qt.TicketId, qt.TicketNumber, qt.TicketCode, a.Status,
                   COALESCE(qc.CurrentServingNumber, 0) AS CurrentServing,
                   a.CreatedAt, a.UpdatedAt
            FROM Appointments a
            JOIN Patients p ON p.PatientId = a.PatientId
            JOIN Doctors d ON d.DoctorId = a.DoctorId
            JOIN Specialties s ON s.SpecialtyId = d.SpecialtyId
            JOIN Clinics c ON c.ClinicId = a.ClinicId
            JOIN DoctorSlots sl ON sl.SlotId = a.SlotId
            LEFT JOIN QueueTickets qt ON qt.AppointmentId = a.AppointmentId
            LEFT JOIN QueueCounters qc ON qc.DoctorId = a.DoctorId AND qc.QueueDate = a.AppointmentDate
            WHERE a.AppointmentId = @aid LIMIT 1;
            """, conn);
        cmd.Parameters.AddWithValue("@aid", id.ToString());
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? MapAppointment(r) : null;
    }

    public async Task<PagedResult<AppointmentDto>> GetAppointmentsByPatientAsync(Guid patientId, int page, int pageSize, CancellationToken ct)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 50);

        await using var conn = await OpenAsync(ct);
        int total;
        await using (var cnt = new MySqlCommand("SELECT COUNT(1) FROM Appointments WHERE PatientId = @pid;", conn))
        {
            cnt.Parameters.AddWithValue("@pid", patientId.ToString());
            total = Convert.ToInt32(await cnt.ExecuteScalarAsync(ct));
        }

        var items = new List<AppointmentDto>();
        await using var cmd = new MySqlCommand("""
            SELECT a.AppointmentId, a.PatientId, p.FullName, p.Phone,
                   a.DoctorId, d.FullName, s.Name, a.ClinicId, c.ClinicName, c.RoomCode, c.Floor,
                   a.SlotId, a.AppointmentDate, sl.StartTime, sl.EndTime, a.Reason,
                   qt.TicketId, qt.TicketNumber, qt.TicketCode, a.Status,
                   COALESCE(qc.CurrentServingNumber, 0) AS CurrentServing,
                   a.CreatedAt, a.UpdatedAt
            FROM Appointments a
            JOIN Patients p ON p.PatientId = a.PatientId
            JOIN Doctors d ON d.DoctorId = a.DoctorId
            JOIN Specialties s ON s.SpecialtyId = d.SpecialtyId
            JOIN Clinics c ON c.ClinicId = a.ClinicId
            JOIN DoctorSlots sl ON sl.SlotId = a.SlotId
            LEFT JOIN QueueTickets qt ON qt.AppointmentId = a.AppointmentId
            LEFT JOIN QueueCounters qc ON qc.DoctorId = a.DoctorId AND qc.QueueDate = a.AppointmentDate
            WHERE a.PatientId = @pid
            ORDER BY a.CreatedAt DESC
            LIMIT @take OFFSET @skip;
            """, conn);
        cmd.Parameters.AddWithValue("@pid", patientId.ToString());
        cmd.Parameters.AddWithValue("@take", pageSize);
        cmd.Parameters.AddWithValue("@skip", (page - 1) * pageSize);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) items.Add(MapAppointment(r));
        return new PagedResult<AppointmentDto>(items, page, pageSize, total);
    }

    public async Task<PagedResult<AppointmentDto>> GetStaffAppointmentsAsync(int? doctorId, string? date, string? status, int page, int pageSize, CancellationToken ct)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        await using var conn = await OpenAsync(ct);
        var where = """
            WHERE (@did IS NULL OR a.DoctorId = @did)
              AND (@date = '' OR a.AppointmentDate = @date)
              AND (@status = '' OR a.Status = @status)
            """;

        int total;
        await using (var cnt = new MySqlCommand($"SELECT COUNT(1) FROM Appointments a {where};", conn))
        {
            cnt.Parameters.AddWithValue("@did", doctorId.HasValue ? doctorId.Value : DBNull.Value);
            cnt.Parameters.AddWithValue("@date", date ?? "");
            cnt.Parameters.AddWithValue("@status", status ?? "");
            total = Convert.ToInt32(await cnt.ExecuteScalarAsync(ct));
        }

        var items = new List<AppointmentDto>();
        await using var cmd = new MySqlCommand($"""
            SELECT a.AppointmentId, a.PatientId, p.FullName, p.Phone,
                   a.DoctorId, d.FullName, s.Name, a.ClinicId, c.ClinicName, c.RoomCode, c.Floor,
                   a.SlotId, a.AppointmentDate, sl.StartTime, sl.EndTime, a.Reason,
                   qt.TicketId, qt.TicketNumber, qt.TicketCode, a.Status,
                   COALESCE(qc.CurrentServingNumber, 0) AS CurrentServing,
                   a.CreatedAt, a.UpdatedAt
            FROM Appointments a
            JOIN Patients p ON p.PatientId = a.PatientId
            JOIN Doctors d ON d.DoctorId = a.DoctorId
            JOIN Specialties s ON s.SpecialtyId = d.SpecialtyId
            JOIN Clinics c ON c.ClinicId = a.ClinicId
            JOIN DoctorSlots sl ON sl.SlotId = a.SlotId
            LEFT JOIN QueueTickets qt ON qt.AppointmentId = a.AppointmentId
            LEFT JOIN QueueCounters qc ON qc.DoctorId = a.DoctorId AND qc.QueueDate = a.AppointmentDate
            {where}
            ORDER BY a.AppointmentDate DESC, COALESCE(qt.TicketNumber, 99999), sl.StartTime
            LIMIT @take OFFSET @skip;
            """, conn);
        cmd.Parameters.AddWithValue("@did", doctorId.HasValue ? doctorId.Value : DBNull.Value);
        cmd.Parameters.AddWithValue("@date", date ?? "");
        cmd.Parameters.AddWithValue("@status", status ?? "");
        cmd.Parameters.AddWithValue("@take", pageSize);
        cmd.Parameters.AddWithValue("@skip", (page - 1) * pageSize);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) items.Add(MapAppointment(r));
        return new PagedResult<AppointmentDto>(items, page, pageSize, total);
    }

    public async Task CancelAppointmentAsync(Guid appointmentId, Guid? callerPatientId, bool isPrivileged, Guid? userId, string correlationId, CancellationToken ct)
    {
        await using var conn = await OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        Guid ownerPatientId;
        int doctorId, clinicId, slotId;
        string status;
        Guid? ticketId = null;
        int? ticketNum = null;
        string? ticketCode = null;

        await using (var cmd = new MySqlCommand("""
            SELECT a.PatientId, a.DoctorId, a.ClinicId, a.SlotId, a.Status,
                   qt.TicketId, qt.TicketNumber, qt.TicketCode
            FROM Appointments a
            LEFT JOIN QueueTickets qt ON qt.AppointmentId = a.AppointmentId
            WHERE a.AppointmentId = @aid
            FOR UPDATE;
            """, conn, tx))
        {
            cmd.Parameters.AddWithValue("@aid", appointmentId.ToString());
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct))
                throw new BusinessException("APPOINTMENT_NOT_FOUND", "Không tìm thấy lịch hẹn để hủy.", 404);

            ownerPatientId = Guid.Parse(r.GetString(0));
            doctorId = r.GetInt32(1);
            clinicId = r.GetInt32(2);
            slotId = r.GetInt32(3);
            status = r.GetString(4);
            if (!r.IsDBNull(5)) ticketId = Guid.Parse(r.GetString(5));
            if (!r.IsDBNull(6)) ticketNum = r.GetInt32(6);
            if (!r.IsDBNull(7)) ticketCode = r.GetString(7);
        }

        if (!isPrivileged && callerPatientId != ownerPatientId)
            throw new BusinessException("FORBIDDEN", "Bạn không có quyền hủy lịch hẹn của người khác.", 403);

        if (status is "Completed" or "Serving" or "Cancelled")
            throw new BusinessException("CANNOT_CANCEL", $"Không thể hủy lịch hẹn đang ở trạng thái '{status}'.", 400);

        await using (var upd = new MySqlCommand("""
            UPDATE Appointments SET Status = 'Cancelled' WHERE AppointmentId = @aid;
            UPDATE QueueTickets SET Status = 'Cancelled' WHERE AppointmentId = @aid;
            UPDATE DoctorSlots SET Status = 'Available' WHERE SlotId = @sid;
            """, conn, tx))
        {
            upd.Parameters.AddWithValue("@aid", appointmentId.ToString());
            upd.Parameters.AddWithValue("@sid", slotId);
            await upd.ExecuteNonQueryAsync(ct);
        }

        await InsertEventOutboxAsync(conn, tx, new QueueDomainEvent(
            Guid.NewGuid().ToString(), RabbitMqTopology.RoutingKeys.AppointmentCancelled, "1.0",
            DateTimeOffset.UtcNow, correlationId, appointmentId, ticketId, ownerPatientId,
            doctorId, clinicId, ticketNum, ticketCode, null, "Cancelled",
            $"Lịch hẹn đã bị hủy{(ticketCode is not null ? $" ({ticketCode})" : "")}"), ct);

        await AddAuditAsync(conn, tx, userId, "CANCEL_APPOINTMENT", "Appointment", appointmentId.ToString(), $"PrevStatus={status}", ct);
        await tx.CommitAsync(ct);
    }

    // =========================================================================
    // HÀNG ĐỢI & NGHIỆP VỤ BÁC SĨ / NHÂN VIÊN
    // =========================================================================
    public async Task<QueueStatusDto?> GetQueueStatusAsync(int doctorId, string? date, CancellationToken ct)
    {
        var queueDate = string.IsNullOrWhiteSpace(date) ? DateOnly.FromDateTime(DateTime.Now).ToString("yyyy-MM-dd") : date;
        await using var conn = await OpenAsync(ct);

        string docName, spec, clinicName, room, floor, prefix;
        int clinicId, currentServing;
        await using (var cmd = new MySqlCommand("""
            SELECT d.FullName, s.Name, d.ClinicId, c.ClinicName, c.RoomCode, c.Floor, d.TicketPrefix,
                   COALESCE(qc.CurrentServingNumber, 0)
            FROM Doctors d
            JOIN Specialties s ON s.SpecialtyId = d.SpecialtyId
            JOIN Clinics c ON c.ClinicId = d.ClinicId
            LEFT JOIN QueueCounters qc ON qc.DoctorId = d.DoctorId AND qc.QueueDate = @date
            WHERE d.DoctorId = @did LIMIT 1;
            """, conn))
        {
            cmd.Parameters.AddWithValue("@did", doctorId);
            cmd.Parameters.AddWithValue("@date", queueDate);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) return null;
            docName = r.GetString(0);
            spec = r.GetString(1);
            clinicId = r.GetInt32(2);
            clinicName = r.GetString(3);
            room = r.GetString(4);
            floor = r.GetString(5);
            prefix = r.GetString(6);
            currentServing = r.GetInt32(7);
        }

        string? servingPatient = null;
        Guid? servingTicketId = null;
        Guid? servingAppId = null;
        await using (var srvCmd = new MySqlCommand("""
            SELECT qt.TicketId, qt.AppointmentId, p.FullName, qt.TicketNumber
            FROM QueueTickets qt
            JOIN Appointments a ON a.AppointmentId = qt.AppointmentId
            JOIN Patients p ON p.PatientId = a.PatientId
            WHERE qt.DoctorId = @did AND qt.QueueDate = @date AND qt.Status IN ('Called','Serving')
            ORDER BY qt.CalledAt DESC LIMIT 1;
            """, conn))
        {
            srvCmd.Parameters.AddWithValue("@did", doctorId);
            srvCmd.Parameters.AddWithValue("@date", queueDate);
            await using var r = await srvCmd.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct))
            {
                servingTicketId = Guid.Parse(r.GetString(0));
                servingAppId = Guid.Parse(r.GetString(1));
                servingPatient = r.GetString(2);
                currentServing = r.GetInt32(3);
            }
        }

        var waiting = new List<QueueItemDto>();
        await using (var waitCmd = new MySqlCommand("""
            SELECT qt.TicketId, qt.AppointmentId, qt.TicketNumber, qt.TicketCode, p.FullName,
                   sl.StartTime, sl.EndTime, qt.Status, qt.CreatedAt, qt.CalledAt
            FROM QueueTickets qt
            JOIN Appointments a ON a.AppointmentId = qt.AppointmentId
            JOIN Patients p ON p.PatientId = a.PatientId
            JOIN DoctorSlots sl ON sl.SlotId = a.SlotId
            WHERE qt.DoctorId = @did AND qt.QueueDate = @date AND qt.Status IN ('Waiting','CheckedIn')
            ORDER BY qt.TicketNumber ASC;
            """, conn))
        {
            waitCmd.Parameters.AddWithValue("@did", doctorId);
            waitCmd.Parameters.AddWithValue("@date", queueDate);
            await using var r = await waitCmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                waiting.Add(new QueueItemDto(
                    Guid.Parse(r.GetString(0)),
                    Guid.Parse(r.GetString(1)),
                    r.GetInt32(2),
                    r.GetString(3),
                    r.GetString(4),
                    $"{r.GetTimeSpan(5):hh\\:mm} - {r.GetTimeSpan(6):hh\\:mm}",
                    r.GetString(7),
                    ToOffset(r.GetDateTime(8)),
                    r.IsDBNull(9) ? null : ToOffset(r.GetDateTime(9))));
            }
        }

        return new QueueStatusDto(
            doctorId, docName, spec, clinicId, clinicName, room, floor, queueDate,
            currentServing, currentServing > 0 ? $"{prefix}-{currentServing:D3}" : "—",
            servingPatient, servingTicketId, servingAppId, waiting.Count, waiting, DateTimeOffset.UtcNow);
    }

    public async Task<CallNextResponse> CallNextAsync(int doctorId, string? date, Guid? userId, string correlationId, CancellationToken ct)
    {
        var queueDate = string.IsNullOrWhiteSpace(date) ? DateOnly.FromDateTime(DateTime.Now).ToString("yyyy-MM-dd") : date;
        await using var conn = await OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        Guid ticketId, appointmentId, patientId;
        int ticketNumber, clinicId;
        string ticketCode, patientName;

        await using (var cmd = new MySqlCommand("""
            SELECT qt.TicketId, qt.AppointmentId, a.PatientId, qt.TicketNumber, qt.TicketCode, qt.ClinicId, p.FullName
            FROM QueueTickets qt
            JOIN Appointments a ON a.AppointmentId = qt.AppointmentId
            JOIN Patients p ON p.PatientId = a.PatientId
            WHERE qt.DoctorId = @did AND qt.QueueDate = @date AND qt.Status IN ('Waiting','CheckedIn')
            ORDER BY CASE WHEN qt.Status = 'CheckedIn' THEN 0 ELSE 1 END, qt.TicketNumber ASC
            LIMIT 1
            FOR UPDATE;
            """, conn, tx))
        {
            cmd.Parameters.AddWithValue("@did", doctorId);
            cmd.Parameters.AddWithValue("@date", queueDate);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct))
                throw new BusinessException("QUEUE_EMPTY", "Không còn bệnh nhân nào đang chờ trong hàng đợi.", 404);

            ticketId = Guid.Parse(r.GetString(0));
            appointmentId = Guid.Parse(r.GetString(1));
            patientId = Guid.Parse(r.GetString(2));
            ticketNumber = r.GetInt32(3);
            ticketCode = r.GetString(4);
            clinicId = r.GetInt32(5);
            patientName = r.GetString(6);
        }

        // Hoàn tất lượt đang phục vụ trước đó nếu còn
        await using (var updPrev = new MySqlCommand("""
            UPDATE Appointments a
            JOIN QueueTickets qt ON qt.AppointmentId = a.AppointmentId
            SET a.Status = 'Completed', qt.Status = 'Completed', qt.CompletedAt = CURRENT_TIMESTAMP(3)
            WHERE qt.DoctorId = @did AND qt.QueueDate = @date AND qt.Status IN ('Called','Serving');
            """, conn, tx))
        {
            updPrev.Parameters.AddWithValue("@did", doctorId);
            updPrev.Parameters.AddWithValue("@date", queueDate);
            await updPrev.ExecuteNonQueryAsync(ct);
        }

        await using (var upd = new MySqlCommand("""
            UPDATE QueueTickets SET Status = 'Serving', CalledAt = CURRENT_TIMESTAMP(3) WHERE TicketId = @tid;
            UPDATE Appointments SET Status = 'Serving' WHERE AppointmentId = @aid;
            INSERT INTO QueueCounters (DoctorId, QueueDate, LastIssuedNumber, CurrentServingNumber)
            VALUES (@did, @date, @num, @num)
            ON DUPLICATE KEY UPDATE CurrentServingNumber = @num;
            """, conn, tx))
        {
            upd.Parameters.AddWithValue("@tid", ticketId.ToString());
            upd.Parameters.AddWithValue("@aid", appointmentId.ToString());
            upd.Parameters.AddWithValue("@did", doctorId);
            upd.Parameters.AddWithValue("@date", queueDate);
            upd.Parameters.AddWithValue("@num", ticketNumber);
            await upd.ExecuteNonQueryAsync(ct);
        }

        await InsertEventOutboxAsync(conn, tx, new QueueDomainEvent(
            Guid.NewGuid().ToString(), RabbitMqTopology.RoutingKeys.TurnCalled, "1.0",
            DateTimeOffset.UtcNow, correlationId, appointmentId, ticketId, patientId,
            doctorId, clinicId, ticketNumber, ticketCode, ticketNumber, "Serving",
            $"Mời số {ticketCode} - {patientName}"), ct);

        await AddAuditAsync(conn, tx, userId, "CALL_NEXT", "QueueTicket", ticketId.ToString(), $"Code={ticketCode}", ct);
        await tx.CommitAsync(ct);

        return new CallNextResponse(doctorId, ticketId, appointmentId, ticketNumber, ticketCode, patientName, DateTimeOffset.UtcNow);
    }

    public async Task UpdateTicketStatusAsync(int doctorId, Guid ticketId, string newStatus, string routingKey, Guid? userId, string correlationId, CancellationToken ct)
    {
        await using var conn = await OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        Guid appointmentId, patientId;
        int clinicId, ticketNum;
        string ticketCode;

        await using (var cmd = new MySqlCommand("""
            SELECT qt.AppointmentId, a.PatientId, qt.ClinicId, qt.TicketNumber, qt.TicketCode
            FROM QueueTickets qt
            JOIN Appointments a ON a.AppointmentId = qt.AppointmentId
            WHERE qt.TicketId = @tid AND qt.DoctorId = @did
            FOR UPDATE;
            """, conn, tx))
        {
            cmd.Parameters.AddWithValue("@tid", ticketId.ToString());
            cmd.Parameters.AddWithValue("@did", doctorId);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct))
                throw new BusinessException("TICKET_NOT_FOUND", "Không tìm thấy phiếu số thứ tự.", 404);
            appointmentId = Guid.Parse(r.GetString(0));
            patientId = Guid.Parse(r.GetString(1));
            clinicId = r.GetInt32(2);
            ticketNum = r.GetInt32(3);
            ticketCode = r.GetString(4);
        }

        var completedSql = newStatus == "Completed" ? ", CompletedAt = CURRENT_TIMESTAMP(3)" : "";
        await using (var upd = new MySqlCommand($"""
            UPDATE QueueTickets SET Status = @st{completedSql} WHERE TicketId = @tid;
            UPDATE Appointments SET Status = @st WHERE AppointmentId = @aid;
            """, conn, tx))
        {
            upd.Parameters.AddWithValue("@st", newStatus);
            upd.Parameters.AddWithValue("@tid", ticketId.ToString());
            upd.Parameters.AddWithValue("@aid", appointmentId.ToString());
            await upd.ExecuteNonQueryAsync(ct);
        }

        await InsertEventOutboxAsync(conn, tx, new QueueDomainEvent(
            Guid.NewGuid().ToString(), routingKey, "1.0", DateTimeOffset.UtcNow,
            correlationId, appointmentId, ticketId, patientId, doctorId, clinicId,
            ticketNum, ticketCode, null, newStatus, $"Cập nhật phiếu {ticketCode}: {newStatus}"), ct);

        await AddAuditAsync(conn, tx, userId, $"TICKET_{newStatus.ToUpperInvariant()}", "QueueTicket", ticketId.ToString(), $"Code={ticketCode}", ct);
        await tx.CommitAsync(ct);
    }

    public async Task<IReadOnlyList<QueueStatusDto>> GetAllQueuesAsync(string? date, CancellationToken ct)
    {
        var doctors = await GetDoctorsAsync(null, null, includeInactive: false, ct);
        var result = new List<QueueStatusDto>();
        foreach (var d in doctors)
        {
            var q = await GetQueueStatusAsync(d.Id, date, ct);
            if (q is not null) result.Add(q);
        }
        return result;
    }

    // =========================================================================
    // ADMIN QUẢN TRỊ & THỐNG KÊ
    // =========================================================================
    public async Task<SystemOverviewDto> GetSystemOverviewAsync(string? date, CancellationToken ct)
    {
        var qDate = string.IsNullOrWhiteSpace(date) ? DateOnly.FromDateTime(DateTime.Now).ToString("yyyy-MM-dd") : date;
        await using var conn = await OpenAsync(ct);

        int totalApp, waiting, serving, completed, cancelled, activeDocs, pendingOutbox, failedOutbox;
        await using (var cmd = new MySqlCommand("""
            SELECT
              (SELECT COUNT(1) FROM Appointments WHERE AppointmentDate = @date),
              (SELECT COUNT(1) FROM Appointments WHERE AppointmentDate = @date AND Status IN ('PendingQueue','Queued','CheckedIn')),
              (SELECT COUNT(1) FROM Appointments WHERE AppointmentDate = @date AND Status IN ('Called','Serving')),
              (SELECT COUNT(1) FROM Appointments WHERE AppointmentDate = @date AND Status = 'Completed'),
              (SELECT COUNT(1) FROM Appointments WHERE AppointmentDate = @date AND Status = 'Cancelled'),
              (SELECT COUNT(1) FROM Doctors WHERE IsActive = 1),
              (SELECT COUNT(1) FROM OutboxMessages WHERE Status = 'Pending'),
              (SELECT COUNT(1) FROM OutboxMessages WHERE Status = 'Failed');
            """, conn))
        {
            cmd.Parameters.AddWithValue("@date", qDate);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            await r.ReadAsync(ct);
            totalApp = Convert.ToInt32(r.GetInt64(0));
            waiting = Convert.ToInt32(r.GetInt64(1));
            serving = Convert.ToInt32(r.GetInt64(2));
            completed = Convert.ToInt32(r.GetInt64(3));
            cancelled = Convert.ToInt32(r.GetInt64(4));
            activeDocs = Convert.ToInt32(r.GetInt64(5));
            pendingOutbox = Convert.ToInt32(r.GetInt64(6));
            failedOutbox = Convert.ToInt32(r.GetInt64(7));
        }

        var queues = await GetAllQueuesAsync(qDate, ct);
        return new SystemOverviewDto(totalApp, waiting, serving, completed, cancelled, activeDocs, pendingOutbox, failedOutbox, queues);
    }

    public async Task<int> CreateSpecialtyAsync(CreateSpecialtyRequest req, CancellationToken ct)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = new MySqlCommand("INSERT INTO Specialties (Name, Description) VALUES (@n, @d); SELECT LAST_INSERT_ID();", conn);
        cmd.Parameters.AddWithValue("@n", req.Name.Trim());
        cmd.Parameters.AddWithValue("@d", req.Description.Trim());
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
    }

    public async Task<int> CreateClinicAsync(CreateClinicRequest req, CancellationToken ct)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = new MySqlCommand("""
            INSERT INTO Clinics (ClinicName, RoomCode, Floor, Address, Phone)
            VALUES (@n, @rc, @f, @a, @p);
            SELECT LAST_INSERT_ID();
            """, conn);
        cmd.Parameters.AddWithValue("@n", req.ClinicName.Trim());
        cmd.Parameters.AddWithValue("@rc", req.RoomCode.Trim());
        cmd.Parameters.AddWithValue("@f", req.Floor.Trim());
        cmd.Parameters.AddWithValue("@a", req.Address.Trim());
        cmd.Parameters.AddWithValue("@p", req.Phone.Trim());
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
    }

    public async Task<int> CreateDoctorAsync(CreateDoctorRequest req, CancellationToken ct)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = new MySqlCommand("""
            INSERT INTO Doctors (FullName, SpecialtyId, ClinicId, Description, AvatarUrl, TicketPrefix, IsActive)
            VALUES (@n, @s, @c, @d, @a, @p, 1);
            SELECT LAST_INSERT_ID();
            """, conn);
        cmd.Parameters.AddWithValue("@n", req.FullName.Trim());
        cmd.Parameters.AddWithValue("@s", req.SpecialtyId);
        cmd.Parameters.AddWithValue("@c", req.ClinicId);
        cmd.Parameters.AddWithValue("@d", req.Description.Trim());
        cmd.Parameters.AddWithValue("@a", string.IsNullOrWhiteSpace(req.AvatarUrl) ? "/images/doctor-1.png" : req.AvatarUrl.Trim());
        cmd.Parameters.AddWithValue("@p", string.IsNullOrWhiteSpace(req.TicketPrefix) ? "D" : req.TicketPrefix.Trim().ToUpperInvariant());
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
    }

    public async Task SetDoctorStatusAsync(int doctorId, bool isActive, CancellationToken ct)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = new MySqlCommand("UPDATE Doctors SET IsActive = @a WHERE DoctorId = @id;", conn);
        cmd.Parameters.AddWithValue("@a", isActive ? 1 : 0);
        cmd.Parameters.AddWithValue("@id", doctorId);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<int> GenerateScheduleSlotsAsync(CreateScheduleSlotsRequest req, CancellationToken ct)
    {
        if (!DateOnly.TryParse(req.WorkingDate, out var date) ||
            !TimeOnly.TryParse(req.StartTime, out var start) ||
            !TimeOnly.TryParse(req.EndTime, out var end) ||
            end <= start)
            throw new BusinessException("INVALID_SCHEDULE", "Ngày hoặc khung giờ làm việc không hợp lệ.", 400);

        var step = Math.Clamp(req.SlotMinutes, 10, 120);
        await using var conn = await OpenAsync(ct);
        await using var schCmd = new MySqlCommand("""
            INSERT IGNORE INTO DoctorSchedules (DoctorId, WorkingDate, StartTime, EndTime)
            VALUES (@d, @date, @s, @e);
            """, conn);
        schCmd.Parameters.AddWithValue("@d", req.DoctorId);
        schCmd.Parameters.AddWithValue("@date", date.ToString("yyyy-MM-dd"));
        schCmd.Parameters.AddWithValue("@s", start.ToString("HH:mm:ss"));
        schCmd.Parameters.AddWithValue("@e", end.ToString("HH:mm:ss"));
        await schCmd.ExecuteNonQueryAsync(ct);

        int created = 0;
        var cursor = start;
        while (cursor.AddMinutes(step) <= end)
        {
            var slotEnd = cursor.AddMinutes(step);
            await using var slCmd = new MySqlCommand("""
                INSERT IGNORE INTO DoctorSlots (DoctorId, WorkingDate, StartTime, EndTime, Status)
                VALUES (@d, @date, @s, @e, 'Available');
                """, conn);
            slCmd.Parameters.AddWithValue("@d", req.DoctorId);
            slCmd.Parameters.AddWithValue("@date", date.ToString("yyyy-MM-dd"));
            slCmd.Parameters.AddWithValue("@s", cursor.ToString("HH:mm:ss"));
            slCmd.Parameters.AddWithValue("@e", slotEnd.ToString("HH:mm:ss"));
            created += await slCmd.ExecuteNonQueryAsync(ct);
            cursor = slotEnd;
        }
        return created;
    }

    public async Task<IReadOnlyList<AdminUserDto>> GetAdminUsersAsync(CancellationToken ct)
    {
        var map = new Dictionary<Guid, (string Email, string Name, string Phone, bool Active, DateTimeOffset Created, List<string> Roles)>();
        await using var conn = await OpenAsync(ct);
        await using var cmd = new MySqlCommand("""
            SELECT u.UserId, u.Email, u.FullName, u.Phone, u.IsActive, u.CreatedAt, r.RoleName
            FROM Users u
            LEFT JOIN UserRoles ur ON ur.UserId = u.UserId
            LEFT JOIN Roles r ON r.RoleId = ur.RoleId
            ORDER BY u.CreatedAt DESC;
            """, conn);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var uid = Guid.Parse(r.GetString(0));
            if (!map.TryGetValue(uid, out var item))
            {
                item = (r.GetString(1), r.GetString(2), r.GetString(3), r.GetBoolean(4), ToOffset(r.GetDateTime(5)), []);
                map[uid] = item;
            }
            if (!r.IsDBNull(6)) item.Roles.Add(r.GetString(6));
        }
        return map.Select(kv => new AdminUserDto(kv.Key, kv.Value.Email, kv.Value.Name, kv.Value.Phone, kv.Value.Active, kv.Value.Roles, kv.Value.Created)).ToList();
    }

    public async Task SetUserStatusAsync(Guid userId, bool isActive, CancellationToken ct)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = new MySqlCommand("UPDATE Users SET IsActive = @a WHERE UserId = @id;", conn);
        cmd.Parameters.AddWithValue("@a", isActive ? 1 : 0);
        cmd.Parameters.AddWithValue("@id", userId.ToString());
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task SetUserRoleAsync(Guid userId, string roleName, CancellationToken ct)
    {
        await using var conn = await OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        await using (var del = new MySqlCommand("DELETE FROM UserRoles WHERE UserId = @uid;", conn, tx))
        {
            del.Parameters.AddWithValue("@uid", userId.ToString());
            await del.ExecuteNonQueryAsync(ct);
        }
        await using (var ins = new MySqlCommand("""
            INSERT INTO UserRoles (UserId, RoleId)
            SELECT @uid, RoleId FROM Roles WHERE RoleName = @r;
            """, conn, tx))
        {
            ins.Parameters.AddWithValue("@uid", userId.ToString());
            ins.Parameters.AddWithValue("@r", roleName.Trim());
            if (await ins.ExecuteNonQueryAsync(ct) == 0)
                throw new BusinessException("INVALID_ROLE", "Vai trò không hợp lệ.", 400);
        }
        await tx.CommitAsync(ct);
    }

    // =========================================================================
    // HELPERS (NỘI BỘ)
    // =========================================================================
    private static async Task<IReadOnlyList<string>> GetUserRolesAsync(MySqlConnection conn, Guid userId, CancellationToken ct)
    {
        var roles = new List<string>();
        await using var cmd = new MySqlCommand("""
            SELECT r.RoleName FROM UserRoles ur JOIN Roles r ON r.RoleId = ur.RoleId WHERE ur.UserId = @uid;
            """, conn);
        cmd.Parameters.AddWithValue("@uid", userId.ToString());
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) roles.Add(r.GetString(0));
        return roles;
    }

    private static async Task InsertEventOutboxAsync(MySqlConnection conn, MySqlTransaction tx, QueueDomainEvent evt, CancellationToken ct)
    {
        await using var cmd = new MySqlCommand("""
            INSERT INTO OutboxMessages
                (OutboxId, MessageKind, Destination, RoutingKey, EventType, Payload, CorrelationId, AppointmentId, Status)
            VALUES
                (@oid, 'Event', @dest, @rk, @et, @payload, @cid, @aid, 'Pending');
            """, conn, tx);
        cmd.Parameters.AddWithValue("@oid", evt.EventId);
        cmd.Parameters.AddWithValue("@dest", RabbitMqTopology.QueueEventsExchange);
        cmd.Parameters.AddWithValue("@rk", evt.EventType);
        cmd.Parameters.AddWithValue("@et", evt.EventType);
        cmd.Parameters.AddWithValue("@payload", JsonSerializer.Serialize(evt));
        cmd.Parameters.AddWithValue("@cid", evt.CorrelationId);
        cmd.Parameters.AddWithValue("@aid", evt.AppointmentId.ToString());
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task AddAuditAsync(MySqlConnection conn, MySqlTransaction tx, Guid? userId, string action, string entityType, string entityId, string details, CancellationToken ct)
    {
        await using var cmd = new MySqlCommand("""
            INSERT INTO AuditLogs (UserId, Action, EntityType, EntityId, Details)
            VALUES (@uid, @act, @et, @eid, @det);
            """, conn, tx);
        cmd.Parameters.AddWithValue("@uid", userId.HasValue ? userId.Value.ToString() : DBNull.Value);
        cmd.Parameters.AddWithValue("@act", action);
        cmd.Parameters.AddWithValue("@et", entityType);
        cmd.Parameters.AddWithValue("@eid", entityId);
        cmd.Parameters.AddWithValue("@det", details);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static AppointmentDto MapAppointment(MySqlDataReader r)
    {
        var qNum = r.IsDBNull(17) ? (int?)null : r.GetInt32(17);
        var currentServing = r.GetInt32(20);
        var status = r.GetString(19);
        var turnsAhead = qNum.HasValue && status is "Queued" or "CheckedIn"
            ? Math.Max(0, qNum.Value - currentServing)
            : 0;
        return new AppointmentDto(
            Id: Guid.Parse(r.GetString(0)),
            PatientId: Guid.Parse(r.GetString(1)),
            PatientName: r.GetString(2),
            PhoneNumber: r.GetString(3),
            DoctorId: r.GetInt32(4),
            DoctorName: r.GetString(5),
            Specialty: r.GetString(6),
            ClinicId: r.GetInt32(7),
            ClinicName: r.GetString(8),
            RoomCode: r.GetString(9),
            Floor: r.GetString(10),
            SlotId: r.GetInt32(11),
            AppointmentDate: r.GetDateOnly(12).ToString("yyyy-MM-dd"),
            TimeRange: $"{r.GetTimeSpan(13):hh\\:mm} - {r.GetTimeSpan(14):hh\\:mm}",
            Reason: r.GetString(15),
            TicketId: r.IsDBNull(16) ? null : Guid.Parse(r.GetString(16)),
            QueueNumber: qNum,
            TicketCode: r.IsDBNull(18) ? null : r.GetString(18),
            Status: status,
            CurrentServingNumber: currentServing,
            TurnsAhead: turnsAhead,
            EstimatedWaitMinutes: turnsAhead * 5,
            CreatedAt: ToOffset(r.GetDateTime(21)),
            UpdatedAt: ToOffset(r.GetDateTime(22)));
    }

    private static DateTimeOffset ToOffset(DateTime dt)
        => new(DateTime.SpecifyKind(dt, DateTimeKind.Utc));
}
