# Bài 5 — gRPC

Bài làm gồm hai solution độc lập theo Phần 2 và Phần 3 của tài liệu:

- [CalcGrpc](CalcGrpc/README.md): hợp đồng `calculator.proto`, mã sinh hai phía, bốn phép tính unary và server streaming.
- [EduSubmit gRPC](GrpcSubmissionSystem/README.md): REST nhận bài ở cổng 5000, gọi dịch vụ chấm gRPC ở cổng 5101, kèm BT1 `GetSubmissionHistory`.

Yêu cầu .NET 10 SDK. Mỗi solution có README với lệnh build/chạy và kết quả đã kiểm tra. Mã gRPC được sinh trong `obj/` khi build; không sửa mã sinh.
