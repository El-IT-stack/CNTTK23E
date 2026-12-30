# Đề tài 10 - Hệ thống đấu giá trực tuyến (Localhost)

Hệ thống đầy đủ theo kiến trúc:
`Bidder Clients -> Auction API -> gRPC -> Bid Validation Service`
`       ^               | BidAccepted / AuctionEnded Event`
`       | SignalR       v`
`       +-- Auction Hub <- RabbitMQ -> Audit Worker -> MySQL`

## 1. Yêu cầu cài đặt
- **.NET 8 SDK** (https://dotnet.microsoft.com/download/dotnet/8.0)
- **MySQL Server & MySQL Workbench**
- **Docker Desktop** (để chạy nhanh RabbitMQ) — hoặc cài RabbitMQ trực tiếp trên localhost cổng `5672`.

## 2. Cấu hình Database trong MySQL Workbench
1. Mở **MySQL Workbench** và kết nối tới `localhost`.
2. Mở file `database/auction_db.sql` và nhấn **Execute (biểu tượng tia sét)** để tạo database `online_auction_db` cùng 3 bảng:
   - `auctions` (phiên đấu giá)
   - `bids` (lượt trả giá)
   - `audit_logs` (lịch sử sự kiện do Audit Worker ghi)
3. Cập nhật mật khẩu MySQL của bạn tại 2 file:
   - `AuctionApi/appsettings.json`
   - `AuditWorker/appsettings.json`
   (thay `YOUR_PASSWORD` bằng mật khẩu root MySQL của bạn).

## 3. Khởi động hệ thống
### Cách 1: Chạy nhanh trên Windows
1. Chạy file `run_all.bat` (sẽ tự bật RabbitMQ qua Docker và mở 3 cửa sổ Terminal cho 3 service).
2. Mở trình duyệt truy cập: **http://localhost:5000**

### Cách 2: Chạy thủ công bằng Terminal
1. Bật RabbitMQ:
   ```bash
   docker compose up -d
   ```
   *(Trang quản lý RabbitMQ: http://localhost:15672 — tài khoản: `guest` / `guest`)*
2. Mở 3 cửa sổ Terminal chạy lần lượt:
   - Terminal 1: `cd BidValidationService && dotnet run` *(gRPC - cổng 5001)*
   - Terminal 2: `cd AuditWorker && dotnet run` *(Worker ghi lịch sử)*
   - Terminal 3: `cd AuctionApi && dotnet run` *(Web + REST API + SignalR - cổng 5000)*
3. Mở **2 tab trình duyệt** cùng truy cập **http://localhost:5000**, chọn cùng một phiên đấu giá và thử trả giá để kiểm tra cập nhật **realtime** qua SignalR và lịch sử trong MySQL Workbench (`SELECT * FROM online_auction_db.audit_logs;`).

## 4. Các API tối thiểu đã hỗ trợ
- `POST /auctions` — Tạo phiên đấu giá
- `GET /auctions` — Tra cứu danh sách phiên đấu giá
- `GET /auctions/{id}` — Chi tiết phiên đấu giá
- `POST /auctions/{id}/bids` — Gửi mức giá mới (kiểm tra qua gRPC, lưu DB, phát sự kiện RabbitMQ)
- `GET /auctions/{id}/bids` — Lịch sử trả giá
- `POST /auctions/{id}/end` — Kết thúc phiên đấu giá và xác định người thắng
- `GET /auctions/{id}/audit` — Tra cứu log sự kiện do Audit Worker ghi nhận
