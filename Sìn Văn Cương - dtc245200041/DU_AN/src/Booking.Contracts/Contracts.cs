namespace Booking.Contracts;

// =========================================================================
// LỖI CHUẨN & PHÂN TRANG (Chương 2)
// =========================================================================
public sealed record ApiError(string Code, string Message, string? CorrelationId = null);

public sealed record PagedResult<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int TotalCount);

// =========================================================================
// XÁC THỰC & TÀI KHOẢN
// =========================================================================
public static class AppRoles
{
    public const string Patient = "Patient";
    public const string Doctor = "Doctor";
    public const string Staff = "Staff";
    public const string Admin = "Admin";
}

public sealed record RegisterRequest(
    string FullName,
    string Email,
    string Phone,
    string Password,
    string? DateOfBirth = null,
    string? Gender = null);

public sealed record LoginRequest(string Email, string Password);

public sealed record AuthUserDto(
    Guid UserId,
    string Email,
    string FullName,
    string Phone,
    IReadOnlyList<string> Roles,
    Guid? PatientId,
    int? DoctorId);

public sealed record AuthResponse(string AccessToken, DateTimeOffset ExpiresAt, AuthUserDto User);

public sealed record UpdatePatientProfileRequest(
    string FullName,
    string Phone,
    string? DateOfBirth,
    string? Gender);

public sealed record PatientProfileDto(
    Guid PatientId,
    Guid? UserId,
    string FullName,
    string Phone,
    string Email,
    string? DateOfBirth,
    string Gender);

// =========================================================================
// DANH MỤC & ĐẶT LỊCH (REST DTO - Chương 2)
// =========================================================================
public sealed record SpecialtyDto(int SpecialtyId, string Name, string Description, bool IsActive);

public sealed record ClinicDto(
    int ClinicId,
    string ClinicName,
    string RoomCode,
    string Floor,
    string Address,
    string Phone,
    bool IsActive);

public sealed record DoctorDto(
    int Id,
    string FullName,
    int SpecialtyId,
    string Specialty,
    int ClinicId,
    string ClinicName,
    string RoomCode,
    string Floor,
    string Description,
    string AvatarUrl,
    string TicketPrefix,
    int CurrentServingNumber,
    string CurrentServingCode,
    int WaitingCount,
    int AvailableSlotCount,
    bool IsActive);

public sealed record TimeSlotDto(
    int Id,
    int DoctorId,
    string WorkingDate,
    string StartTime,
    string EndTime,
    string TimeRange,
    string Status,
    bool IsBooked);

public sealed record CreateAppointmentRequest(
    int DoctorId,
    int SlotId,
    string? Reason = null,
    string? PatientName = null,
    string? PhoneNumber = null);

public sealed record AppointmentDto(
    Guid Id,
    Guid PatientId,
    string PatientName,
    string PhoneNumber,
    int DoctorId,
    string DoctorName,
    string Specialty,
    int ClinicId,
    string ClinicName,
    string RoomCode,
    string Floor,
    int SlotId,
    string AppointmentDate,
    string TimeRange,
    string Reason,
    Guid? TicketId,
    int? QueueNumber,
    string? TicketCode,
    string Status,
    int CurrentServingNumber,
    int TurnsAhead,
    int EstimatedWaitMinutes,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record AppointmentAcceptedResponse(
    Guid AppointmentId,
    string Status,
    string StatusUrl,
    string CorrelationId,
    AppointmentDto Appointment);

public sealed record QueueItemDto(
    Guid TicketId,
    Guid AppointmentId,
    int QueueNumber,
    string TicketCode,
    string PatientName,
    string TimeRange,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? CalledAt);

public sealed record QueueStatusDto(
    int DoctorId,
    string DoctorName,
    string Specialty,
    int ClinicId,
    string ClinicName,
    string RoomCode,
    string Floor,
    string QueueDate,
    int CurrentServingNumber,
    string CurrentServingCode,
    string? ServingPatientName,
    Guid? ServingTicketId,
    Guid? ServingAppointmentId,
    int TotalWaiting,
    IReadOnlyList<QueueItemDto> WaitingList,
    DateTimeOffset UpdatedAt);

public sealed record CallNextResponse(
    int DoctorId,
    Guid TicketId,
    Guid AppointmentId,
    int CurrentServingNumber,
    string TicketCode,
    string ServingPatientName,
    DateTimeOffset UpdatedAt);

// =========================================================================
// ADMIN REQUESTS
// =========================================================================
public sealed record CreateSpecialtyRequest(string Name, string Description);
public sealed record CreateClinicRequest(string ClinicName, string RoomCode, string Floor, string Address, string Phone);
public sealed record CreateDoctorRequest(
    string FullName,
    int SpecialtyId,
    int ClinicId,
    string Description,
    string TicketPrefix,
    string? AvatarUrl = null);
public sealed record UpdateDoctorStatusRequest(bool IsActive);
public sealed record CreateScheduleSlotsRequest(
    int DoctorId,
    string WorkingDate,
    string StartTime,
    string EndTime,
    int SlotMinutes = 30);
public sealed record UpdateUserStatusRequest(bool IsActive);
public sealed record UpdateUserRoleRequest(string RoleName);

public sealed record AdminUserDto(
    Guid UserId,
    string Email,
    string FullName,
    string Phone,
    bool IsActive,
    IReadOnlyList<string> Roles,
    DateTimeOffset CreatedAt);

public sealed record SystemOverviewDto(
    int TotalAppointmentsToday,
    int TotalWaiting,
    int TotalServing,
    int TotalCompleted,
    int TotalCancelled,
    int ActiveDoctors,
    int PendingOutboxMessages,
    int FailedOutboxMessages,
    IReadOnlyList<QueueStatusDto> Queues);

// =========================================================================
// HỢP ĐỒNG THÔNG ĐIỆP RABBITMQ (Chương 6 - Job & Chương 7 - Event)
// =========================================================================
public sealed record IssueQueueNumberJob(
    string MessageId,
    Guid AppointmentId,
    Guid PatientId,
    int DoctorId,
    int ClinicId,
    string QueueDate,
    DateTimeOffset RequestedAt,
    string CorrelationId);

public sealed record QueueDomainEvent(
    string EventId,
    string EventType,
    string Version,
    DateTimeOffset OccurredAt,
    string CorrelationId,
    Guid AppointmentId,
    Guid? TicketId,
    Guid? PatientId,
    int DoctorId,
    int ClinicId,
    int? TicketNumber,
    string? TicketCode,
    int? CurrentServingNumber,
    string Status,
    string? Summary = null);
