-- ============================================================================
-- ĐỀ TÀI 09: HỆ THỐNG ĐẶT LỊCH KHÁM VÀ QUẢN LÝ HÀNG ĐỢI (AN TÂM CARE)
-- Database: MySQL 8.4 (Laragon) | Charset: utf8mb4
-- ============================================================================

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
