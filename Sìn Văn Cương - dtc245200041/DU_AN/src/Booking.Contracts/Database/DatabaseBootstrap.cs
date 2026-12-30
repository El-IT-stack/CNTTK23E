using Booking.Contracts.Security;
using Microsoft.Extensions.Logging;
using MySqlConnector;

namespace Booking.Contracts.Database;

/// <summary>
/// Tạo database, chạy migration SQL và seed dữ liệu mẫu (MySQL 8.4 / Laragon).
/// </summary>
public static class DatabaseBootstrap
{
    public static async Task InitializeAsync(string connectionString, ILogger logger, CancellationToken ct = default)
    {
        var builder = new MySqlConnectionStringBuilder(connectionString);
        var dbName = builder.Database;
        if (string.IsNullOrWhiteSpace(dbName))
            throw new InvalidOperationException("Thiếu tên Database trong ConnectionStrings:DefaultConnection.");

        // 1. Tạo database nếu chưa tồn tại (thuận tiện khi chạy Laragon mới)
        var serverConnStr = new MySqlConnectionStringBuilder(connectionString) { Database = "" }.ConnectionString;
        await using (var conn = new MySqlConnection(serverConnStr))
        {
            await conn.OpenAsync(ct);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = $"CREATE DATABASE IF NOT EXISTS `{dbName.Replace("`", "")}` CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;";
            await cmd.ExecuteNonQueryAsync(ct);
        }

        // 2. Chạy schema và seed danh mục
        await using var db = new MySqlConnection(connectionString);
        await db.OpenAsync(ct);

        await ExecuteSqlAsync(db, SchemaSql, ct);
        await ExecuteSqlAsync(db, SeedCatalogSql, ct);
        await SeedAccountsAndSchedulesAsync(db, ct);

        logger.LogInformation("Database MySQL {Database} đã sẵn sàng.", dbName);
    }

    private static async Task ExecuteSqlAsync(MySqlConnection conn, string sql, CancellationToken ct)
    {
        foreach (var statement in sql.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (string.IsNullOrWhiteSpace(statement)) continue;
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = statement;
            await cmd.ExecuteNonQueryAsync(ct);
        }
    }

    private static async Task SeedAccountsAndSchedulesAsync(MySqlConnection conn, CancellationToken ct)
    {
        var demoAccounts = new[]
        {
            (Email: "admin@antam.vn", Name: "Quản trị viên Hệ thống", Phone: "0901000001", Role: AppRoles.Admin, Pass: "Admin@123", DoctorId: (int?)null, IsPatient: false),
            (Email: "staff@antam.vn", Name: "Nguyễn Thị Lan (Lễ tân)", Phone: "0901000002", Role: AppRoles.Staff, Pass: "Staff@123", DoctorId: (int?)null, IsPatient: false),
            (Email: "bs.vy@antam.vn", Name: "BS. Trần Thảo Vy", Phone: "0901000003", Role: AppRoles.Doctor, Pass: "Doctor@123", DoctorId: (int?)1, IsPatient: false),
            (Email: "bs.tuan@antam.vn", Name: "BS. Nguyễn Minh Tuấn", Phone: "0901000004", Role: AppRoles.Doctor, Pass: "Doctor@123", DoctorId: (int?)2, IsPatient: false),
            (Email: "bs.nam@antam.vn", Name: "BS. Lê Hoàng Nam", Phone: "0901000005", Role: AppRoles.Doctor, Pass: "Doctor@123", DoctorId: (int?)3, IsPatient: false),
            (Email: "benhnhan@antam.vn", Name: "Bé Minh Khang", Phone: "0912345678", Role: AppRoles.Patient, Pass: "Patient@123", DoctorId: (int?)null, IsPatient: true),
            (Email: "an.nguyen@antam.vn", Name: "Nguyễn Văn An", Phone: "0987654321", Role: AppRoles.Patient, Pass: "Patient@123", DoctorId: (int?)null, IsPatient: true)
        };

        foreach (var acc in demoAccounts)
        {
            await using var checkCmd = conn.CreateCommand();
            checkCmd.CommandText = "SELECT UserId FROM Users WHERE Email = @email LIMIT 1;";
            checkCmd.Parameters.AddWithValue("@email", acc.Email);
            var existing = await checkCmd.ExecuteScalarAsync(ct);

            string userId;
            if (existing is null)
            {
                userId = Guid.NewGuid().ToString();
                await using var insUser = conn.CreateCommand();
                insUser.CommandText = """
                    INSERT INTO Users (UserId, Email, PasswordHash, FullName, Phone, IsActive)
                    VALUES (@id, @email, @hash, @name, @phone, 1);
                    """;
                insUser.Parameters.AddWithValue("@id", userId);
                insUser.Parameters.AddWithValue("@email", acc.Email);
                insUser.Parameters.AddWithValue("@hash", PasswordHasher.Hash(acc.Pass));
                insUser.Parameters.AddWithValue("@name", acc.Name);
                insUser.Parameters.AddWithValue("@phone", acc.Phone);
                await insUser.ExecuteNonQueryAsync(ct);

                await using var insRole = conn.CreateCommand();
                insRole.CommandText = """
                    INSERT IGNORE INTO UserRoles (UserId, RoleId)
                    SELECT @uid, RoleId FROM Roles WHERE RoleName = @role;
                    """;
                insRole.Parameters.AddWithValue("@uid", userId);
                insRole.Parameters.AddWithValue("@role", acc.Role);
                await insRole.ExecuteNonQueryAsync(ct);
            }
            else
            {
                userId = existing.ToString()!;
            }

            if (acc.DoctorId.HasValue)
            {
                await using var linkDoc = conn.CreateCommand();
                linkDoc.CommandText = "UPDATE Doctors SET UserId = @uid WHERE DoctorId = @did AND UserId IS NULL;";
                linkDoc.Parameters.AddWithValue("@uid", userId);
                linkDoc.Parameters.AddWithValue("@did", acc.DoctorId.Value);
                await linkDoc.ExecuteNonQueryAsync(ct);
            }

            if (acc.IsPatient)
            {
                await using var checkPat = conn.CreateCommand();
                checkPat.CommandText = "SELECT COUNT(1) FROM Patients WHERE UserId = @uid;";
                checkPat.Parameters.AddWithValue("@uid", userId);
                if (Convert.ToInt64(await checkPat.ExecuteScalarAsync(ct)) == 0)
                {
                    await using var insPat = conn.CreateCommand();
                    insPat.CommandText = """
                        INSERT INTO Patients (PatientId, UserId, FullName, Phone, Email, Gender)
                        VALUES (@pid, @uid, @name, @phone, @email, 'Nam');
                        """;
                    insPat.Parameters.AddWithValue("@pid", Guid.NewGuid().ToString());
                    insPat.Parameters.AddWithValue("@uid", userId);
                    insPat.Parameters.AddWithValue("@name", acc.Name);
                    insPat.Parameters.AddWithValue("@phone", acc.Phone);
                    insPat.Parameters.AddWithValue("@email", acc.Email);
                    await insPat.ExecuteNonQueryAsync(ct);
                }
            }
        }

        // Seed lịch khám & khung giờ cho 3 ngày tới (Hôm nay, Ngày mai, Ngày kia)
        var today = DateOnly.FromDateTime(DateTime.Now);
        var slotStarts = new[] { "08:00", "08:30", "09:00", "09:30", "10:15", "14:00", "14:30", "15:00" };
        for (int docId = 1; docId <= 3; docId++)
        {
            for (int dayOffset = 0; dayOffset < 3; dayOffset++)
            {
                var date = today.AddDays(dayOffset).ToString("yyyy-MM-dd");
                await using var insSch = conn.CreateCommand();
                insSch.CommandText = """
                    INSERT IGNORE INTO DoctorSchedules (DoctorId, WorkingDate, StartTime, EndTime)
                    VALUES (@did, @date, '08:00:00', '16:00:00');
                    """;
                insSch.Parameters.AddWithValue("@did", docId);
                insSch.Parameters.AddWithValue("@date", date);
                await insSch.ExecuteNonQueryAsync(ct);

                foreach (var st in slotStarts)
                {
                    var start = TimeOnly.Parse(st);
                    var end = start.AddMinutes(30);
                    await using var insSlot = conn.CreateCommand();
                    insSlot.CommandText = """
                        INSERT IGNORE INTO DoctorSlots (DoctorId, WorkingDate, StartTime, EndTime, Status)
                        VALUES (@did, @date, @start, @end, 'Available');
                        """;
                    insSlot.Parameters.AddWithValue("@did", docId);
                    insSlot.Parameters.AddWithValue("@date", date);
                    insSlot.Parameters.AddWithValue("@start", start.ToString("HH:mm:ss"));
                    insSlot.Parameters.AddWithValue("@end", end.ToString("HH:mm:ss"));
                    await insSlot.ExecuteNonQueryAsync(ct);
                }

                await using var insCounter = conn.CreateCommand();
                insCounter.CommandText = """
                    INSERT IGNORE INTO QueueCounters (DoctorId, QueueDate, LastIssuedNumber, CurrentServingNumber)
                    VALUES (@did, @date, 0, 0);
                    """;
                insCounter.Parameters.AddWithValue("@did", docId);
                insCounter.Parameters.AddWithValue("@date", date);
                await insCounter.ExecuteNonQueryAsync(ct);
            }
        }
    }

    private const string SchemaSql = """
        CREATE TABLE IF NOT EXISTS Roles (
            RoleId INT AUTO_INCREMENT PRIMARY KEY,
            RoleName VARCHAR(40) NOT NULL UNIQUE
        ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

        CREATE TABLE IF NOT EXISTS Users (
            UserId CHAR(36) NOT NULL PRIMARY KEY,
            Email VARCHAR(150) NOT NULL UNIQUE,
            PasswordHash VARCHAR(255) NOT NULL,
            FullName VARCHAR(120) NOT NULL,
            Phone VARCHAR(20) NOT NULL DEFAULT '',
            IsActive TINYINT(1) NOT NULL DEFAULT 1,
            CreatedAt DATETIME(3) NOT NULL DEFAULT CURRENT_TIMESTAMP(3)
        ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

        CREATE TABLE IF NOT EXISTS UserRoles (
            UserId CHAR(36) NOT NULL,
            RoleId INT NOT NULL,
            PRIMARY KEY (UserId, RoleId),
            CONSTRAINT fk_userroles_user FOREIGN KEY (UserId) REFERENCES Users(UserId) ON DELETE CASCADE,
            CONSTRAINT fk_userroles_role FOREIGN KEY (RoleId) REFERENCES Roles(RoleId) ON DELETE CASCADE
        ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

        CREATE TABLE IF NOT EXISTS Patients (
            PatientId CHAR(36) NOT NULL PRIMARY KEY,
            UserId CHAR(36) NULL UNIQUE,
            FullName VARCHAR(120) NOT NULL,
            Phone VARCHAR(20) NOT NULL,
            Email VARCHAR(150) NOT NULL DEFAULT '',
            DateOfBirth DATE NULL,
            Gender VARCHAR(16) NOT NULL DEFAULT 'Khác',
            CreatedAt DATETIME(3) NOT NULL DEFAULT CURRENT_TIMESTAMP(3),
            CONSTRAINT fk_patients_user FOREIGN KEY (UserId) REFERENCES Users(UserId) ON DELETE SET NULL,
            INDEX idx_patients_phone (Phone)
        ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

        CREATE TABLE IF NOT EXISTS Specialties (
            SpecialtyId INT AUTO_INCREMENT PRIMARY KEY,
            Name VARCHAR(100) NOT NULL UNIQUE,
            Description VARCHAR(300) NOT NULL DEFAULT '',
            IsActive TINYINT(1) NOT NULL DEFAULT 1
        ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

        CREATE TABLE IF NOT EXISTS Clinics (
            ClinicId INT AUTO_INCREMENT PRIMARY KEY,
            ClinicName VARCHAR(150) NOT NULL,
            RoomCode VARCHAR(40) NOT NULL,
            Floor VARCHAR(40) NOT NULL DEFAULT 'Tầng 1',
            Address VARCHAR(250) NOT NULL DEFAULT '120 Nguyễn Trãi, Q.1, TP.HCM',
            Phone VARCHAR(20) NOT NULL DEFAULT '1900 6868',
            IsActive TINYINT(1) NOT NULL DEFAULT 1,
            UNIQUE KEY uq_clinic_room (ClinicName, RoomCode)
        ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

        CREATE TABLE IF NOT EXISTS Doctors (
            DoctorId INT AUTO_INCREMENT PRIMARY KEY,
            UserId CHAR(36) NULL UNIQUE,
            FullName VARCHAR(120) NOT NULL,
            SpecialtyId INT NOT NULL,
            ClinicId INT NOT NULL,
            Description VARCHAR(500) NOT NULL DEFAULT '',
            AvatarUrl VARCHAR(250) NOT NULL DEFAULT '',
            TicketPrefix VARCHAR(4) NOT NULL DEFAULT 'A',
            IsActive TINYINT(1) NOT NULL DEFAULT 1,
            CONSTRAINT fk_doctors_user FOREIGN KEY (UserId) REFERENCES Users(UserId) ON DELETE SET NULL,
            CONSTRAINT fk_doctors_specialty FOREIGN KEY (SpecialtyId) REFERENCES Specialties(SpecialtyId),
            CONSTRAINT fk_doctors_clinic FOREIGN KEY (ClinicId) REFERENCES Clinics(ClinicId),
            INDEX idx_doctors_specialty (SpecialtyId),
            INDEX idx_doctors_clinic (ClinicId)
        ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

        CREATE TABLE IF NOT EXISTS DoctorSchedules (
            ScheduleId INT AUTO_INCREMENT PRIMARY KEY,
            DoctorId INT NOT NULL,
            WorkingDate DATE NOT NULL,
            StartTime TIME NOT NULL,
            EndTime TIME NOT NULL,
            CONSTRAINT fk_schedules_doctor FOREIGN KEY (DoctorId) REFERENCES Doctors(DoctorId) ON DELETE CASCADE,
            UNIQUE KEY uq_doctor_schedule (DoctorId, WorkingDate, StartTime)
        ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

        CREATE TABLE IF NOT EXISTS DoctorSlots (
            SlotId INT AUTO_INCREMENT PRIMARY KEY,
            DoctorId INT NOT NULL,
            WorkingDate DATE NOT NULL,
            StartTime TIME NOT NULL,
            EndTime TIME NOT NULL,
            Status VARCHAR(20) NOT NULL DEFAULT 'Available',
            CONSTRAINT fk_slots_doctor FOREIGN KEY (DoctorId) REFERENCES Doctors(DoctorId) ON DELETE CASCADE,
            UNIQUE KEY uq_doctor_slot (DoctorId, WorkingDate, StartTime),
            INDEX idx_slots_lookup (DoctorId, WorkingDate, Status)
        ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

        CREATE TABLE IF NOT EXISTS Appointments (
            AppointmentId CHAR(36) NOT NULL PRIMARY KEY,
            PatientId CHAR(36) NOT NULL,
            DoctorId INT NOT NULL,
            ClinicId INT NOT NULL,
            SlotId INT NOT NULL,
            AppointmentDate DATE NOT NULL,
            Reason VARCHAR(300) NOT NULL DEFAULT '',
            Status VARCHAR(24) NOT NULL DEFAULT 'PendingQueue',
            ActiveSlotLock INT GENERATED ALWAYS AS (CASE WHEN Status <> 'Cancelled' THEN SlotId ELSE NULL END) STORED,
            CreatedAt DATETIME(3) NOT NULL DEFAULT CURRENT_TIMESTAMP(3),
            UpdatedAt DATETIME(3) NOT NULL DEFAULT CURRENT_TIMESTAMP(3) ON UPDATE CURRENT_TIMESTAMP(3),
            CONSTRAINT fk_appointments_patient FOREIGN KEY (PatientId) REFERENCES Patients(PatientId),
            CONSTRAINT fk_appointments_doctor FOREIGN KEY (DoctorId) REFERENCES Doctors(DoctorId),
            CONSTRAINT fk_appointments_clinic FOREIGN KEY (ClinicId) REFERENCES Clinics(ClinicId),
            CONSTRAINT fk_appointments_slot FOREIGN KEY (SlotId) REFERENCES DoctorSlots(SlotId),
            UNIQUE KEY uq_appointments_active_slot (ActiveSlotLock),
            INDEX idx_appointments_patient (PatientId, CreatedAt),
            INDEX idx_appointments_doctor_date (DoctorId, AppointmentDate, Status)
        ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

        CREATE TABLE IF NOT EXISTS QueueCounters (
            CounterId INT AUTO_INCREMENT PRIMARY KEY,
            DoctorId INT NOT NULL,
            QueueDate DATE NOT NULL,
            LastIssuedNumber INT NOT NULL DEFAULT 0,
            CurrentServingNumber INT NOT NULL DEFAULT 0,
            CONSTRAINT fk_counters_doctor FOREIGN KEY (DoctorId) REFERENCES Doctors(DoctorId),
            UNIQUE KEY uq_counter_doctor_date (DoctorId, QueueDate)
        ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

        CREATE TABLE IF NOT EXISTS QueueTickets (
            TicketId CHAR(36) NOT NULL PRIMARY KEY,
            AppointmentId CHAR(36) NOT NULL UNIQUE,
            DoctorId INT NOT NULL,
            ClinicId INT NOT NULL,
            QueueDate DATE NOT NULL,
            TicketNumber INT NOT NULL,
            TicketCode VARCHAR(16) NOT NULL,
            Status VARCHAR(24) NOT NULL DEFAULT 'Waiting',
            CreatedAt DATETIME(3) NOT NULL DEFAULT CURRENT_TIMESTAMP(3),
            CalledAt DATETIME(3) NULL,
            CompletedAt DATETIME(3) NULL,
            CONSTRAINT fk_tickets_appointment FOREIGN KEY (AppointmentId) REFERENCES Appointments(AppointmentId),
            CONSTRAINT fk_tickets_doctor FOREIGN KEY (DoctorId) REFERENCES Doctors(DoctorId),
            CONSTRAINT fk_tickets_clinic FOREIGN KEY (ClinicId) REFERENCES Clinics(ClinicId),
            UNIQUE KEY uq_ticket_number_per_day (DoctorId, QueueDate, TicketNumber),
            INDEX idx_tickets_queue (DoctorId, QueueDate, Status, TicketNumber)
        ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

        CREATE TABLE IF NOT EXISTS ProcessedMessages (
            ConsumerName VARCHAR(80) NOT NULL,
            MessageId VARCHAR(120) NOT NULL,
            ProcessedAt DATETIME(3) NOT NULL DEFAULT CURRENT_TIMESTAMP(3),
            PRIMARY KEY (ConsumerName, MessageId)
        ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

        CREATE TABLE IF NOT EXISTS OutboxMessages (
            OutboxId CHAR(36) NOT NULL PRIMARY KEY,
            MessageKind VARCHAR(16) NOT NULL,
            Destination VARCHAR(150) NOT NULL,
            RoutingKey VARCHAR(150) NOT NULL,
            EventType VARCHAR(100) NOT NULL,
            Payload LONGTEXT NOT NULL,
            CorrelationId VARCHAR(100) NOT NULL,
            AppointmentId CHAR(36) NULL,
            Status VARCHAR(20) NOT NULL DEFAULT 'Pending',
            RetryCount INT NOT NULL DEFAULT 0,
            NextAttemptAt DATETIME(3) NOT NULL DEFAULT CURRENT_TIMESTAMP(3),
            LastError VARCHAR(500) NULL,
            CreatedAt DATETIME(3) NOT NULL DEFAULT CURRENT_TIMESTAMP(3),
            PublishedAt DATETIME(3) NULL,
            INDEX idx_outbox_pending (Status, NextAttemptAt, CreatedAt)
        ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

        CREATE TABLE IF NOT EXISTS AuditLogs (
            AuditId BIGINT AUTO_INCREMENT PRIMARY KEY,
            UserId CHAR(36) NULL,
            Action VARCHAR(100) NOT NULL,
            EntityType VARCHAR(60) NOT NULL,
            EntityId VARCHAR(80) NOT NULL,
            Details VARCHAR(1000) NULL,
            CreatedAt DATETIME(3) NOT NULL DEFAULT CURRENT_TIMESTAMP(3),
            INDEX idx_audit_entity (EntityType, EntityId)
        ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;
        """;

    private const string SeedCatalogSql = """
        INSERT IGNORE INTO Roles (RoleId, RoleName) VALUES
            (1, 'Patient'), (2, 'Doctor'), (3, 'Staff'), (4, 'Admin');

        INSERT IGNORE INTO Specialties (SpecialtyId, Name, Description, IsActive) VALUES
            (1, 'Nhi khoa', 'Khám và theo dõi sức khỏe trẻ em từ sơ sinh đến 16 tuổi.', 1),
            (2, 'Nội tổng quát', 'Khám sức khỏe định kỳ, chẩn đoán và điều trị bệnh nội khoa.', 1),
            (3, 'Tai Mũi Họng', 'Chẩn đoán, nội soi và điều trị bệnh lý tai mũi họng.', 1);

        INSERT IGNORE INTO Clinics (ClinicId, ClinicName, RoomCode, Floor, Address, Phone, IsActive) VALUES
            (1, 'An Tâm Care - Phòng khám Nhi', 'Phòng 204', 'Tầng 2', '120 Nguyễn Trãi, Q.1, TP.HCM', '1900 6868', 1),
            (2, 'An Tâm Care - Phòng khám Nội', 'Phòng 102', 'Tầng 1', '120 Nguyễn Trãi, Q.1, TP.HCM', '1900 6868', 1),
            (3, 'An Tâm Care - Phòng khám TMH', 'Phòng 208', 'Tầng 2', '120 Nguyễn Trãi, Q.1, TP.HCM', '1900 6868', 1);

        INSERT IGNORE INTO Doctors (DoctorId, FullName, SpecialtyId, ClinicId, Description, AvatarUrl, TicketPrefix, IsActive) VALUES
            (1, 'BS. Trần Thảo Vy', 1, 1, 'Chuyên khoa I Nhi khoa, 10 năm kinh nghiệm chăm sóc hô hấp và dinh dưỡng trẻ em.', '/images/doctor-1.png', 'A', 1),
            (2, 'BS. Nguyễn Minh Tuấn', 2, 2, 'Thạc sĩ Nội tổng quát, chuyên tầm soát tim mạch, tiểu đường và huyết áp.', '/images/doctor-2.png', 'B', 1),
            (3, 'BS. Lê Hoàng Nam', 3, 3, 'Bác sĩ chuyên khoa Tai Mũi Họng, nội soi không đau cho cả người lớn và trẻ em.', '/images/doctor-3.png', 'C', 1);
        """;
}
