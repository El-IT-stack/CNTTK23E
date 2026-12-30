# Tài liệu API — REST, GraphQL & SignalR

## 1. RESTful API (`Booking.Api` — `http://localhost:5225`)

Swagger/OpenAPI: `http://localhost:5225/swagger`

| Method | Route | Quyền | Mô tả |
|---|---|---|---|
| GET | `/doctors?search=&specialty=` | Public | Danh sách bác sĩ kèm số đang phục vụ, số lượt chờ, slot trống |
| GET | `/doctors/{id}/slots?date=yyyy-MM-dd` | Public | Khung giờ khám (gọi nội bộ `Schedule.Grpc`, fallback DB) |
| POST | `/appointments` | Public / JWT | Đặt lịch khám nguyên tử, ghi Outbox Job, trả **202 Accepted** |
| GET | `/appointments/{id}` | Public / JWT | Chi tiết lịch hẹn và trạng thái cấp số |
| DELETE | `/appointments/{id}` | JWT | Hủy lịch (chủ sở hữu hoặc Staff/Doctor/Admin), giải phóng slot |
| GET | `/queues/{doctorId}?date=` | Public | Trạng thái hàng đợi hiện tại của bác sĩ |
| POST | `/auth/register` | Public | Đăng ký tài khoản bệnh nhân |
| POST | `/auth/login` | Public | Đăng nhập, trả JWT Access Token |
| GET/PUT | `/patients/me` | JWT | Xem/cập nhật hồ sơ bệnh nhân |
| GET | `/patients/me/appointments` | JWT | Danh sách lịch hẹn có phân trang |
| GET | `/staff/queues` | Public | Danh sách hàng đợi tất cả bác sĩ |
| GET | `/staff/appointments` | Doctor/Staff/Admin | Tra cứu lịch hẹn có lọc & phân trang |
| POST | `/queues/{doctorId}/call-next` | Doctor/Staff/Admin | Gọi bệnh nhân tiếp theo + ghi Outbox `queue.turn.called` |
| POST | `/queues/{doctorId}/tickets/{ticketId}/checkin` | Doctor/Staff/Admin | Đánh dấu bệnh nhân đã đến |
| POST | `/queues/{doctorId}/tickets/{ticketId}/complete` | Doctor/Staff/Admin | Hoàn thành lượt khám |
| POST | `/queues/{doctorId}/tickets/{ticketId}/skip` | Doctor/Staff/Admin | Đánh dấu bỏ lượt/vắng mặt |
| GET/POST/PATCH | `/admin/*` | Admin | Quản lý tổng quan, bác sĩ, chuyên khoa, phòng khám, tạo slot, tài khoản |
| GET | `/health`, `/health/ready` | Public | Kiểm tra sống / sẵn sàng (DB + RabbitMQ) |

## 2. GraphQL (`Booking.Api` — `POST /graphql`)

IDE: `http://localhost:5225/graphql` (giới hạn độ sâu truy vấn `maxDepth = 6`, DataLoader chống N+1).

- `patientOverview` (JWT Patient): Thông tin bệnh nhân + lịch hẹn + hàng đợi hiện tại.
- `doctorDashboard(doctorId, date)` (Doctor/Staff/Admin): Bác sĩ + hàng đợi + lịch hẹn trong ngày.
- `managementDashboard(date)` (Admin/Staff): Thống kê tổng quan + Outbox pending/failed + danh sách bác sĩ.
- `doctors(search, specialty)` (Public): Truy vấn danh sách bác sĩ.

## 3. SignalR Hub (`Notification.Api` — `http://localhost:5202/hubs/queue`)

- Hub methods (Groups): `WatchDoctorQueue(doctorId)`, `WatchClinic(clinicId)`, `WatchMyPatientChannel()` (`[Authorize]`), `WatchAppointment(appointmentId)` (`[Authorize]` kiểm tra quyền sở hữu).
- Server events: `QueueTicketIssued`, `QueueTurnCalled`, `NowServingChanged`, `QueuePositionChanged`, `AppointmentCancelled`, `QueueUpdated`.
