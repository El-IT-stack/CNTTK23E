# Dự đoán trước khi thử Bài 5

Ngày 09/12/2026. Ghi bảng này trước khi triển khai các thí nghiệm bổ sung. Kết quả chạy sẽ lưu riêng trong `evidence/` và đối chiếu tại README; không sửa dự đoán theo kết quả.

| Thao tác | Dự đoán | Lý do |
|---|---|---|
| Tắt dịch vụ chấm rồi POST vào REST API | HTTP 503, gRPC Unavailable | API vẫn chạy nhưng không kết nối được dịch vụ nội bộ |
| Đặt GradingUrl thành localhost:5999 | HTTP 503 | Không có dịch vụ nhận ở cổng này |
| Thiếu answerText | HTTP 400 | Bổ sung kiểm tra đầu vào trước khi tạo message Protobuf |
| JSON hỏng / thiếu Content-Type / GET đường dẫn POST | 400 / 415 / 405 | Bị chặn ở tầng REST |
| Gửi HTTP/1.1 tới cổng gRPC 5101 | HTTP 400, thông báo HTTP/2 only | Máy chủ ép HTTP/2 không TLS |
| Chạy dịch vụ chấm chỉ với HTTP/1.1 | API trả 503, gRPC Internal | Kênh gRPC cần HTTP/2 |
| Mô phỏng chấm mất 4 giây, API deadline 3 giây | HTTP 503, DeadlineExceeded | Không đợi vô thời hạn |
| CalcGrpc Number=10 hoặc DelayMs=-1 | InvalidArgument | Máy chủ kiểm tra tham số |
| CalcGrpc Sqrt(16), Sqrt(-4) | 4; InvalidArgument | Không lấy căn bậc hai thực của số âm |
| Countdown(5), deadline 2,5 giây | Nhận 5, 4, 3 rồi DeadlineExceeded | Gửi ngay phần tử đầu, sau đó mỗi giây một phần tử |
| Countdown(5), hủy sau 100 ms | Nhận 5 rồi Cancelled | Token hủy ngắt thời gian chờ trên máy chủ |
| Đổi số trường a=2, b=1 ở client riêng | Subtract(10,3)=-7, Divide(100,4)=0.04 | Máy chủ đọc theo số trường, không theo tên |
| Đổi tên a nhưng giữ field number 1 ở client riêng | Subtract(10,3)=7 | Tên trường không nằm trong dữ liệu nhị phân |
| WatchSubmissions(SV001), chấm xen kẽ SV002 | Chỉ nhận bài SV001 | Mỗi luồng lọc theo mã sinh viên |
| GetSubmissionHistory với mã sinh viên rỗng | InvalidArgument | Không cho truy vấn thiếu khóa |
