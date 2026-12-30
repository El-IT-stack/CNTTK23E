using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using MySqlConnector;

namespace Notification.Api.Hubs;

public static class QueueGroups
{
    public static string ForDoctor(int doctorId) => $"doctor:{doctorId}";
    public static string ForClinic(int clinicId) => $"clinic:{clinicId}";
    public static string ForPatient(Guid patientId) => $"patient:{patientId}";
    public static string ForAppointment(Guid appointmentId) => $"appointment:{appointmentId}";
}

/// <summary>
/// Chương 3: SignalR Hub thời gian thực /hubs/queue.
/// Xác thực quyền trước khi cho phép client tham gia nhóm riêng tư (patient / appointment).
/// </summary>
public sealed class QueueHub(IConfiguration configuration) : Hub
{
    private string ConnectionString =>
        configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException("Thiếu DefaultConnection.");

    // Màn hình bảng chờ công khai của phòng khám / bác sĩ (chỉ đẩy mã số & trạng thái chung)
    public Task WatchDoctorQueue(int doctorId)
        => Groups.AddToGroupAsync(Context.ConnectionId, QueueGroups.ForDoctor(doctorId));

    public Task WatchClinic(int clinicId)
        => Groups.AddToGroupAsync(Context.ConnectionId, QueueGroups.ForClinic(clinicId));

    // Nhóm cá nhân: bắt buộc đăng nhập, chỉ tự vào nhóm patient:{patientId} của chính mình
    [Authorize]
    public Task WatchMyPatientChannel()
    {
        var patientClaim = Context.User?.FindFirstValue("patient_id");
        if (!Guid.TryParse(patientClaim, out var patientId))
            throw new HubException("Tài khoản hiện tại không gắn hồ sơ bệnh nhân.");

        return Groups.AddToGroupAsync(Context.ConnectionId, QueueGroups.ForPatient(patientId));
    }

    // Nhóm lịch hẹn riêng: chỉ chủ sở hữu hoặc Staff/Doctor/Admin mới được tham gia
    [Authorize]
    public async Task WatchAppointment(string appointmentId)
    {
        if (!Guid.TryParse(appointmentId, out var aid))
            throw new HubException("Mã lịch hẹn không hợp lệ.");

        var isPrivileged = Context.User?.IsInRole("Admin") == true
            || Context.User?.IsInRole("Staff") == true
            || Context.User?.IsInRole("Doctor") == true;

        if (!isPrivileged)
        {
            var patientClaim = Context.User?.FindFirstValue("patient_id");
            if (!Guid.TryParse(patientClaim, out var callerPatientId))
                throw new HubException("Bạn không có quyền theo dõi lịch hẹn này.");

            await using var conn = new MySqlConnection(ConnectionString);
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT PatientId FROM Appointments WHERE AppointmentId = @aid LIMIT 1;";
            cmd.Parameters.AddWithValue("@aid", aid.ToString());
            var ownerObj = await cmd.ExecuteScalarAsync();
            if (ownerObj is null || !string.Equals(ownerObj.ToString(), callerPatientId.ToString(), StringComparison.OrdinalIgnoreCase))
                throw new HubException("Không được phép tham gia nhóm lịch hẹn của bệnh nhân khác.");
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, QueueGroups.ForAppointment(aid));
    }
}
