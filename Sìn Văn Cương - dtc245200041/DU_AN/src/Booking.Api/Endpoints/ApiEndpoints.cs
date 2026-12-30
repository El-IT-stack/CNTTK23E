using System.Security.Claims;
using Booking.Api.Auth;
using Booking.Api.Background;
using Booking.Api.Data;
using Booking.Contracts;
using Booking.Contracts.Grpc;
using Booking.Contracts.Messaging;
using Grpc.Core;
using Microsoft.AspNetCore.Authorization;
using MySqlConnector;

namespace Booking.Api.Endpoints;

public static class ApiEndpoints
{
    public static void MapAllEndpoints(this WebApplication app)
    {
        // =========================================================================
        // CẤU HÌNH FRONTEND & HEALTH CHECK (Chương 8)
        // =========================================================================
        app.MapGet("/api/config", (IConfiguration config) => Results.Ok(new
        {
            service = "Booking.Api",
            notificationHubUrl = config["Services:NotificationHubUrl"] ?? "http://localhost:5202/hubs/queue",
            graphqlUrl = "/graphql",
            swaggerUrl = "/swagger"
        }));

        app.MapGet("/health", (OutboxState outbox) => Results.Ok(new
        {
            service = "Booking.Api",
            status = "Healthy",
            rabbitMqConnected = outbox.RabbitMqConnected,
            outboxPublished = outbox.PublishedCount,
            timestamp = DateTimeOffset.UtcNow
        }));

        app.MapGet("/health/ready", async (ClinicRepository repo, OutboxState outbox, CancellationToken ct) =>
        {
            try
            {
                await using var conn = await repo.OpenAsync(ct);
                return Results.Json(new
                {
                    service = "Booking.Api",
                    status = outbox.RabbitMqConnected ? "Ready" : "Degraded",
                    database = "Connected",
                    rabbitMq = outbox.RabbitMqConnected ? "Connected" : "Disconnected",
                    outboxError = outbox.LastError
                }, statusCode: outbox.RabbitMqConnected ? 200 : 503);
            }
            catch (Exception ex)
            {
                return Results.Json(new { service = "Booking.Api", status = "Unhealthy", database = "Disconnected", error = ex.Message }, statusCode: 503);
            }
        });

        // =========================================================================
        // XÁC THỰC & TÀI KHOẢN
        // =========================================================================
        app.MapPost("/auth/register", async (RegisterRequest req, ClinicRepository repo, JwtService jwt, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(req.FullName) || string.IsNullOrWhiteSpace(req.Email) ||
                string.IsNullOrWhiteSpace(req.Phone) || string.IsNullOrWhiteSpace(req.Password) || req.Password.Length < 6)
                return Results.BadRequest(new ApiError("INVALID_REGISTER", "Vui lòng nhập đầy đủ họ tên, email, SĐT và mật khẩu (>= 6 ký tự)."));

            var user = await repo.RegisterPatientAsync(req, ct);
            return Results.Ok(jwt.CreateToken(user));
        });

        app.MapPost("/auth/login", async (LoginRequest req, ClinicRepository repo, JwtService jwt, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(req.Email) || string.IsNullOrWhiteSpace(req.Password))
                return Results.BadRequest(new ApiError("INVALID_LOGIN", "Vui lòng nhập email và mật khẩu."));

            var user = await repo.ValidateLoginAsync(req.Email, req.Password, ct);
            if (user is null)
                return Results.Json(new ApiError("UNAUTHORIZED", "Email hoặc mật khẩu không chính xác."), statusCode: 401);

            return Results.Ok(jwt.CreateToken(user));
        });

        app.MapGet("/patients/me", [Authorize] async (ClaimsPrincipal user, ClinicRepository repo, CancellationToken ct) =>
        {
            var pid = JwtService.GetPatientId(user);
            if (!pid.HasValue) return Results.NotFound(new ApiError("PATIENT_NOT_FOUND", "Tài khoản không gắn hồ sơ bệnh nhân."));
            var profile = await repo.GetPatientProfileAsync(pid.Value, ct);
            return profile is null ? Results.NotFound() : Results.Ok(profile);
        });

        app.MapPut("/patients/me", [Authorize] async (UpdatePatientProfileRequest req, ClaimsPrincipal user, ClinicRepository repo, CancellationToken ct) =>
        {
            var pid = JwtService.GetPatientId(user);
            var uid = JwtService.GetUserId(user);
            if (!pid.HasValue || !uid.HasValue) return Results.Forbid();
            if (string.IsNullOrWhiteSpace(req.FullName) || string.IsNullOrWhiteSpace(req.Phone))
                return Results.BadRequest(new ApiError("INVALID_PROFILE", "Họ tên và số điện thoại không được để trống."));
            return Results.Ok(await repo.UpdatePatientProfileAsync(pid.Value, uid.Value, req, ct));
        });

        app.MapGet("/patients/me/appointments", [Authorize] async (ClaimsPrincipal user, int page = 1, int pageSize = 20, ClinicRepository repo = null!, CancellationToken ct = default) =>
        {
            var pid = JwtService.GetPatientId(user);
            if (!pid.HasValue) return Results.Ok(new PagedResult<AppointmentDto>([], page, pageSize, 0));
            return Results.Ok(await repo.GetAppointmentsByPatientAsync(pid.Value, page, pageSize, ct));
        });

        // =========================================================================
        // RESTFUL API CHÍNH (Chương 2 & gọi gRPC nội bộ Chương 5)
        // =========================================================================
        app.MapGet("/specialties", async (ClinicRepository repo, CancellationToken ct)
            => Results.Ok(await repo.GetSpecialtiesAsync(ct)));

        app.MapGet("/clinics", async (ClinicRepository repo, CancellationToken ct)
            => Results.Ok(await repo.GetClinicsAsync(ct)));

        app.MapGet("/doctors", async (string? search, string? specialty, ClinicRepository repo, CancellationToken ct)
            => Results.Ok(await repo.GetDoctorsAsync(search, specialty, includeInactive: false, ct)));

        // Gọi ClinicScheduleService qua gRPC (HTTP/2 + Deadline); fallback an toàn sang MySQL nếu gRPC tạm dừng
        app.MapGet("/doctors/{id:int}/slots", async (
            int id,
            string? date,
            ClinicScheduleService.ClinicScheduleServiceClient grpcClient,
            ClinicRepository repo,
            ILogger<Program> logger,
            CancellationToken ct) =>
        {
            try
            {
                var reply = await grpcClient.GetDoctorSlotsAsync(
                    new DoctorSlotsRequest { DoctorId = id, WorkingDate = date ?? "" },
                    deadline: DateTime.UtcNow.AddSeconds(3),
                    cancellationToken: ct);

                var slots = reply.Slots.Select(s => new TimeSlotDto(
                    s.SlotId, s.DoctorId, s.WorkingDate, s.StartTime, s.EndTime,
                    $"{s.StartTime} - {s.EndTime}", s.Status, s.Status != "Available")).ToList();

                return Results.Ok(slots);
            }
            catch (RpcException ex) when (ex.StatusCode == StatusCode.NotFound)
            {
                return Results.NotFound(new ApiError("DOCTOR_NOT_FOUND", ex.Status.Detail));
            }
            catch (RpcException ex)
            {
                logger.LogWarning(ex, "[Booking.Api] Schedule.Grpc tạm thời không sẵn sàng ({Status}), đọc trực tiếp DB.", ex.StatusCode);
                return Results.Ok(await repo.GetDoctorSlotsFromDbAsync(id, date, ct));
            }
        });

        // POST /appointments -> 202 Accepted (việc cấp số được RabbitMQ Worker xử lý bất đồng bộ!)
        app.MapPost("/appointments", async (
            CreateAppointmentRequest req,
            HttpContext ctx,
            ClaimsPrincipal user,
            ClinicScheduleService.ClinicScheduleServiceClient grpcClient,
            ClinicRepository repo,
            ILogger<Program> logger,
            CancellationToken ct) =>
        {
            if (req.DoctorId <= 0 || req.SlotId <= 0)
                return Results.BadRequest(new ApiError("INVALID_APPOINTMENT", "Vui lòng chọn bác sĩ và khung giờ hợp lệ."));

            // Bước 1 (Chương 5): Kiểm tra nhanh điều kiện lịch khám qua gRPC nội bộ
            try
            {
                var check = await grpcClient.CheckSlotAvailabilityAsync(
                    new SlotAvailabilityRequest { DoctorId = req.DoctorId, SlotId = req.SlotId },
                    deadline: DateTime.UtcNow.AddSeconds(3),
                    cancellationToken: ct);

                if (!check.IsAvailable)
                    return Results.Conflict(new ApiError("SLOT_UNAVAILABLE", check.Reason));
            }
            catch (RpcException ex)
            {
                logger.LogWarning(ex, "[Booking.Api] Không gọi được Schedule.Grpc ({Status}), tiếp tục kiểm tra khóa dòng DB.", ex.StatusCode);
            }

            // Bước 2 (Chương 2 & 6): Khóa dòng DB + lưu Appointment + ghi Job vào OutboxMessages
            var corrId = ctx.Items["CorrelationId"]?.ToString() ?? Guid.NewGuid().ToString("N");
            var patientId = JwtService.GetPatientId(user);
            var userId = JwtService.GetUserId(user);

            var accepted = await repo.CreateAppointmentAsync(req, patientId, userId, corrId, ct);
            return Results.Accepted(accepted.StatusUrl, accepted);
        });

        app.MapGet("/appointments/{id:guid}", async (Guid id, ClinicRepository repo, CancellationToken ct) =>
        {
            var appDto = await repo.GetAppointmentByIdAsync(id, ct);
            return appDto is null
                ? Results.NotFound(new ApiError("APPOINTMENT_NOT_FOUND", "Không tìm thấy lịch hẹn."))
                : Results.Ok(appDto);
        });

        app.MapDelete("/appointments/{id:guid}", [Authorize] async (Guid id, HttpContext ctx, ClaimsPrincipal user, ClinicRepository repo, CancellationToken ct) =>
        {
            var corrId = ctx.Items["CorrelationId"]?.ToString() ?? Guid.NewGuid().ToString("N");
            await repo.CancelAppointmentAsync(
                id, JwtService.GetPatientId(user), JwtService.IsPrivileged(user), JwtService.GetUserId(user), corrId, ct);
            return Results.NoContent();
        });

        app.MapGet("/queues/{doctorId:int}", async (int doctorId, string? date, ClinicRepository repo, CancellationToken ct) =>
        {
            var q = await repo.GetQueueStatusAsync(doctorId, date, ct);
            return q is null
                ? Results.NotFound(new ApiError("DOCTOR_NOT_FOUND", "Không tìm thấy bác sĩ."))
                : Results.Ok(q);
        });

        // =========================================================================
        // NGHIỆP VỤ BÁC SĨ & NHÂN VIÊN (Staff / Doctor / Admin)
        // =========================================================================
        app.MapPost("/queues/{doctorId:int}/call-next", [Authorize(Roles = "Doctor,Staff,Admin")] async (
            int doctorId, string? date, HttpContext ctx, ClaimsPrincipal user, ClinicRepository repo, CancellationToken ct) =>
        {
            var corrId = ctx.Items["CorrelationId"]?.ToString() ?? Guid.NewGuid().ToString("N");
            var res = await repo.CallNextAsync(doctorId, date, JwtService.GetUserId(user), corrId, ct);
            return Results.Ok(res);
        });

        // Alias giữ tương thích với Booking.Client phiên bản đầu
        app.MapPost("/queues/{doctorId:int}/next", [Authorize(Roles = "Doctor,Staff,Admin")] async (
            int doctorId, string? date, HttpContext ctx, ClaimsPrincipal user, ClinicRepository repo, CancellationToken ct) =>
        {
            var corrId = ctx.Items["CorrelationId"]?.ToString() ?? Guid.NewGuid().ToString("N");
            var res = await repo.CallNextAsync(doctorId, date, JwtService.GetUserId(user), corrId, ct);
            return Results.Ok(res);
        });

        app.MapPost("/queues/{doctorId:int}/tickets/{ticketId:guid}/checkin", [Authorize(Roles = "Doctor,Staff,Admin")] async (
            int doctorId, Guid ticketId, HttpContext ctx, ClaimsPrincipal user, ClinicRepository repo, CancellationToken ct) =>
        {
            var corrId = ctx.Items["CorrelationId"]?.ToString() ?? Guid.NewGuid().ToString("N");
            await repo.UpdateTicketStatusAsync(doctorId, ticketId, "CheckedIn", RabbitMqTopology.RoutingKeys.TurnUpdated, JwtService.GetUserId(user), corrId, ct);
            return Results.Ok(new { ticketId, status = "CheckedIn" });
        });

        app.MapPost("/queues/{doctorId:int}/tickets/{ticketId:guid}/complete", [Authorize(Roles = "Doctor,Staff,Admin")] async (
            int doctorId, Guid ticketId, HttpContext ctx, ClaimsPrincipal user, ClinicRepository repo, CancellationToken ct) =>
        {
            var corrId = ctx.Items["CorrelationId"]?.ToString() ?? Guid.NewGuid().ToString("N");
            await repo.UpdateTicketStatusAsync(doctorId, ticketId, "Completed", RabbitMqTopology.RoutingKeys.TicketCompleted, JwtService.GetUserId(user), corrId, ct);
            return Results.Ok(new { ticketId, status = "Completed" });
        });

        app.MapPost("/queues/{doctorId:int}/tickets/{ticketId:guid}/skip", [Authorize(Roles = "Doctor,Staff,Admin")] async (
            int doctorId, Guid ticketId, HttpContext ctx, ClaimsPrincipal user, ClinicRepository repo, CancellationToken ct) =>
        {
            var corrId = ctx.Items["CorrelationId"]?.ToString() ?? Guid.NewGuid().ToString("N");
            await repo.UpdateTicketStatusAsync(doctorId, ticketId, "Skipped", RabbitMqTopology.RoutingKeys.TurnUpdated, JwtService.GetUserId(user), corrId, ct);
            return Results.Ok(new { ticketId, status = "Skipped" });
        });

        app.MapGet("/staff/queues", async (string? date, ClinicRepository repo, CancellationToken ct)
            => Results.Ok(await repo.GetAllQueuesAsync(date, ct)));

        app.MapGet("/staff/appointments", [Authorize(Roles = "Doctor,Staff,Admin")] async (
            int? doctorId, string? date, string? status, int page = 1, int pageSize = 30, ClinicRepository repo = null!, CancellationToken ct = default)
            => Results.Ok(await repo.GetStaffAppointmentsAsync(doctorId, date, status, page, pageSize, ct)));

        // =========================================================================
        // QUẢN TRỊ VIÊN (Admin)
        // =========================================================================
        var admin = app.MapGroup("/admin").RequireAuthorization(p => p.RequireRole(AppRoles.Admin));

        admin.MapGet("/overview", async (string? date, ClinicRepository repo, CancellationToken ct)
            => Results.Ok(await repo.GetSystemOverviewAsync(date, ct)));

        admin.MapGet("/doctors", async (ClinicRepository repo, CancellationToken ct)
            => Results.Ok(await repo.GetDoctorsAsync(null, null, includeInactive: true, ct)));

        admin.MapPost("/specialties", async (CreateSpecialtyRequest req, ClinicRepository repo, CancellationToken ct)
            => Results.Ok(new { specialtyId = await repo.CreateSpecialtyAsync(req, ct) }));

        admin.MapPost("/clinics", async (CreateClinicRequest req, ClinicRepository repo, CancellationToken ct)
            => Results.Ok(new { clinicId = await repo.CreateClinicAsync(req, ct) }));

        admin.MapPost("/doctors", async (CreateDoctorRequest req, ClinicRepository repo, CancellationToken ct)
            => Results.Ok(new { doctorId = await repo.CreateDoctorAsync(req, ct) }));

        admin.MapPatch("/doctors/{id:int}/status", async (int id, UpdateDoctorStatusRequest req, ClinicRepository repo, CancellationToken ct) =>
        {
            await repo.SetDoctorStatusAsync(id, req.IsActive, ct);
            return Results.NoContent();
        });

        admin.MapPost("/schedules/slots", async (CreateScheduleSlotsRequest req, ClinicRepository repo, CancellationToken ct)
            => Results.Ok(new { createdSlots = await repo.GenerateScheduleSlotsAsync(req, ct) }));

        admin.MapGet("/users", async (ClinicRepository repo, CancellationToken ct)
            => Results.Ok(await repo.GetAdminUsersAsync(ct)));

        admin.MapPatch("/users/{id:guid}/status", async (Guid id, UpdateUserStatusRequest req, ClinicRepository repo, CancellationToken ct) =>
        {
            await repo.SetUserStatusAsync(id, req.IsActive, ct);
            return Results.NoContent();
        });

        admin.MapPatch("/users/{id:guid}/role", async (Guid id, UpdateUserRoleRequest req, ClinicRepository repo, CancellationToken ct) =>
        {
            await repo.SetUserRoleAsync(id, req.RoleName, ct);
            return Results.NoContent();
        });
    }
}
