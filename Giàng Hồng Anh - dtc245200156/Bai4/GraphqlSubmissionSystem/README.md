# GraphqlSubmissionSystem (EduSubmit GraphQL — Bài 4)

Dự án áp dụng GraphQL vào hệ thống EduSubmit trên cổng `5000`, gồm:
- `src/Submission.GraphqlApi`: Máy chủ ASP.NET Core Minimal API cung cấp `GET /`, `GET /api/assignments` (REST để so sánh) và `POST /graphql` (`SimpleGraphqlExecutor`).
- `src/Submission.GraphqlClient`: Máy khách Console chạy 2 màn hình (danh sách gọn sinh viên, bảng điều khiển giảng viên), BT1 (`maxPoints`), kiểm thử lỗi 400 an toàn, so sánh byte REST vs GraphQL và BT3 (benchmark 10 lần gọi).
- `requests.http`: 13 ca kiểm thử HTTP (hợp lệ, lỗi lược đồ, phá thử).

Xem tài liệu thiết kế, giải thích kỹ thuật, kết quả chạy thật và bảng phá thử đầy đủ tại [README.md](../README.md).
