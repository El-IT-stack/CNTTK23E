# Backend C# và PostgreSQL

ASP.NET Core Web API dùng Entity Framework Core với PostgreSQL.

## Kết nối database

Thông tin phát triển cục bộ được đặt trong `appsettings.Development.local.json` (đã thêm vào `.gitignore` để không đưa mật khẩu vào Git). Sao chép `appsettings.Development.local.json.example`, điền chuỗi kết nối của bạn rồi chạy backend.

Khi khởi động, backend tạo các bảng còn thiếu trong database đã cấu hình và thêm tài khoản Admin ban đầu nếu bảng `admin_users` chưa có tài khoản.

## Khôi phục mật khẩu bằng OTP

Trang `/quen-mat-khau` hỗ trợ tài khoản khách hàng và nhân viên đã có email hoặc số điện thoại trong hồ sơ. OTP có hiệu lực 10 phút và chỉ dùng được một lần. Admin hiện đăng nhập bằng username và chưa có thông tin liên hệ trong hồ sơ nên không dùng được luồng này.

Để gửi OTP email qua Gmail, cấu hình `PasswordRecovery:Smtp` trong `appsettings.Development.local.json` hoặc biến môi trường `PasswordRecovery__Smtp__...`. Dùng mật khẩu ứng dụng Gmail cho `Password`, không dùng mật khẩu đăng nhập Gmail. `From` là địa chỉ gửi. Mẫu cấu hình nằm trong `appsettings.Development.local.json.example`.

Trên Windows, nếu Schannel không bắt tay TLS với Gmail, backend dùng `send_otp_email.py` làm phương án dự phòng qua Python/OpenSSL. Cần cài Python và có lệnh `python` trong `PATH`; có thể đổi đường dẫn bằng `PasswordRecovery:Python:Executable`.

Để gửi OTP SMS, điền `PasswordRecovery:Twilio:AccountSid`, `AuthToken` và số Twilio `From`. Số điện thoại người dùng được chuyển sang định dạng Việt Nam `+84` nếu nhập bắt đầu bằng `0`; số quốc tế nên nhập có dấu `+`.

## API quản trị

- `POST /api/auth/login` và `POST /api/auth/logout`
- `GET /api/admin/summary`
- CRUD khách hàng: `/api/admin/customers`
- CRUD nhân viên: `/api/admin/staff`
- Đọc hội thoại, tin nhắn và hiệu suất: `/api/admin/conversations`, `/api/admin/messages`, `/api/admin/performance`
- Đọc/cập nhật cấu hình: `/api/admin/settings`

Các endpoint `/api/admin/*` cần bearer token do API đăng nhập cấp.
