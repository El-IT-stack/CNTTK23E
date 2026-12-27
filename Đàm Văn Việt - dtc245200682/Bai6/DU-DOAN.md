# Dự đoán trước khi chạy — 17/12/2026

| Thao tác | Dự đoán |
|---|---|
| Worker tắt, POST 3 bài | 202; Ready tăng 3, Unacked 0 |
| Thiếu answerText | 400, không đưa việc vào hàng đợi |
| Priority 9 | 400, không đưa việc vào hàng đợi |
| JSON hỏng | 400 trước khi vào handler |
| Ngắt worker trước ACK | Unacked về Ready, lần nhận sau có Redelivered |
| 3 worker, 10 bài | Chia việc; tổng 10, không trùng trong lần chạy không lỗi |
| Notification nghe chung queue | Chia nhau; bài Notification lấy không được chấm |
| Thông điệp hỏng | NACK requeue=false, queue không kẹt |
| Lỗi tạm mô phỏng | NACK requeue=true rồi ACK lần nhận lại |
| Broker không hoạt động | API trả 503 trong thời hạn chờ; không trả 202 giả |
