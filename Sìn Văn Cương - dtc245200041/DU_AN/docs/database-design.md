# Thiết kế Cơ sở dữ liệu (MySQL 8.4 — Laragon)

Script SQL đặt tại `database/001_schema.sql` và `database/002_seed.sql` (đồng thời được `DatabaseBootstrap` tự chạy khi `Booking.Api` khởi động).

## Danh sách bảng chính

- **Phân quyền & người dùng:** `Roles`, `Users`, `UserRoles`, `Patients`
- **Danh mục & lịch khám:** `Specialties`, `Clinics`, `Doctors`, `DoctorSchedules`, `DoctorSlots`
- **Nghiệp vụ đặt lịch & hàng đợi:** `Appointments`, `QueueCounters`, `QueueTickets`
- **Kỹ thuật phân tán:** `ProcessedMessages` (idempotency), `OutboxMessages` (transactional outbox), `AuditLogs`

## Cơ chế chống đặt trùng & trùng số thứ tự

1. **Chống đặt trùng khung giờ:**
   - Trong `CreateAppointmentAsync`, khóa dòng slot bằng `SELECT ... FROM DoctorSlots WHERE SlotId = @sid FOR UPDATE`.
   - Cột sinh `ActiveSlotLock` (`CASE WHEN Status <> 'Cancelled' THEN SlotId ELSE NULL END`) kèm ràng buộc `UNIQUE KEY uq_appointments_active_slot`.
2. **Chống cấp trùng số thứ tự (khi chạy nhiều `Queue.Worker`):**
   - Khóa `Appointments` bằng `FOR UPDATE`.
   - Tăng bộ đếm nguyên tử `INSERT INTO QueueCounters ... ON DUPLICATE KEY UPDATE LastIssuedNumber = LAST_INSERT_ID(LastIssuedNumber + 1)`.
   - Ràng buộc `UNIQUE (DoctorId, QueueDate, TicketNumber)` và `UNIQUE (AppointmentId)` trên `QueueTickets`.
   - Kiểm tra idempotency qua khóa chính `(ConsumerName, MessageId)` trên `ProcessedMessages`.
