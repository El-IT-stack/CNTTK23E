using System.Security.Claims;
using Booking.Api.Auth;
using Booking.Api.Data;
using Booking.Contracts;
using GreenDonut;
using HotChocolate.Authorization;

namespace Booking.Api.GraphQL;

// =========================================================================
// Chương 4: DataLoader xử lý vấn đề N+1 khi truy vấn thông tin hàng đợi
// =========================================================================
public sealed class DoctorQueueDataLoader(
    ClinicRepository repo,
    IBatchScheduler batchScheduler,
    DataLoaderOptions options)
    : BatchDataLoader<int, QueueStatusDto?>(batchScheduler, options)
{
    protected override async Task<IReadOnlyDictionary<int, QueueStatusDto?>> LoadBatchAsync(
        IReadOnlyList<int> keys,
        CancellationToken cancellationToken)
    {
        var all = await repo.GetAllQueuesAsync(null, cancellationToken);
        var map = all.ToDictionary(q => q.DoctorId, q => (QueueStatusDto?)q);
        return keys.ToDictionary(k => k, k => map.TryGetValue(k, out var val) ? val : null);
    }
}

public sealed record PatientOverviewGql(
    PatientProfileDto? Patient,
    IReadOnlyList<AppointmentDto> UpcomingAppointments,
    QueueStatusDto? ActiveQueue);

public sealed record DoctorDashboardGql(
    DoctorDto? Doctor,
    QueueStatusDto? Queue,
    IReadOnlyList<AppointmentDto> TodayAppointments);

public sealed record ManagementDashboardGql(
    SystemOverviewDto Overview,
    IReadOnlyList<DoctorDto> Doctors);

/// <summary>
/// Chương 4: GraphQL Query phục vụ màn hình đọc dữ liệu tổng hợp (tránh gọi nhiều REST API).
/// Có kiểm tra quyền tại Resolver, phân trang, DataLoader và giới hạn độ sâu truy vấn.
/// </summary>
public sealed class ClinicQuery
{
    [Authorize]
    public async Task<PatientOverviewGql> GetPatientOverview(
        ClaimsPrincipal user,
        [Service] ClinicRepository repo,
        DoctorQueueDataLoader queueLoader,
        CancellationToken ct)
    {
        var patientId = JwtService.GetPatientId(user)
            ?? throw new GraphQLException("Tài khoản hiện tại không phải bệnh nhân.");

        var profile = await repo.GetPatientProfileAsync(patientId, ct);
        var paged = await repo.GetAppointmentsByPatientAsync(patientId, 1, 20, ct);

        var activeApp = paged.Items.FirstOrDefault(a => a.Status is "PendingQueue" or "Queued" or "CheckedIn" or "Called" or "Serving");
        var activeQueue = activeApp is not null
            ? await queueLoader.LoadAsync(activeApp.DoctorId, ct)
            : null;

        return new PatientOverviewGql(profile, paged.Items, activeQueue);
    }

    [Authorize(Roles = [AppRoles.Doctor, AppRoles.Staff, AppRoles.Admin])]
    public async Task<DoctorDashboardGql> GetDoctorDashboard(
        int? doctorId,
        string? date,
        ClaimsPrincipal user,
        [Service] ClinicRepository repo,
        DoctorQueueDataLoader queueLoader,
        CancellationToken ct)
    {
        var targetDoctorId = doctorId ?? JwtService.GetDoctorId(user) ?? 1;
        var doctors = await repo.GetDoctorsAsync(null, null, includeInactive: false, ct);
        var doctor = doctors.FirstOrDefault(d => d.Id == targetDoctorId);
        var queue = await queueLoader.LoadAsync(targetDoctorId, ct);
        var qDate = string.IsNullOrWhiteSpace(date) ? DateOnly.FromDateTime(DateTime.Now).ToString("yyyy-MM-dd") : date;
        var apps = await repo.GetStaffAppointmentsAsync(targetDoctorId, qDate, null, 1, 50, ct);

        return new DoctorDashboardGql(doctor, queue, apps.Items);
    }

    [Authorize(Roles = [AppRoles.Admin, AppRoles.Staff])]
    public async Task<ManagementDashboardGql> GetManagementDashboard(
        string? date,
        [Service] ClinicRepository repo,
        CancellationToken ct)
    {
        var overview = await repo.GetSystemOverviewAsync(date, ct);
        var doctors = await repo.GetDoctorsAsync(null, null, includeInactive: true, ct);
        return new ManagementDashboardGql(overview, doctors);
    }

    public async Task<IReadOnlyList<DoctorDto>> GetDoctors(
        string? search,
        string? specialty,
        [Service] ClinicRepository repo,
        CancellationToken ct)
        => await repo.GetDoctorsAsync(search, specialty, includeInactive: false, ct);
}
