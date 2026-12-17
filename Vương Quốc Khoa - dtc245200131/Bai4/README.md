# Bài 4: Các kiểu API phía máy khách — REST và GraphQL

Thư mục tổng hợp bài thực hành **Bài 4** môn *Phát triển ứng dụng phân tán* (.NET 10, ASP.NET Core Minimal API), gồm đầy đủ hai phần theo tài liệu hướng dẫn `Bai4_REST-va-GraphQL.pdf`:

1. **[`BookGraphql/`](./BookGraphql/)** *(Phần 2 — Cơ bản)*:
   - Tự tay xây dựng máy chủ GraphQL tối giản (`POST /graphql` trên cổng `5200`) với 4 bước: nhận truy vấn, phân tích trường bằng Regex, kiểm tra hợp lệ theo lược đồ thu nhỏ, định hình dữ liệu bằng `Dictionary<string, object?>`.
   - Máy khách Console gửi 3 truy vấn (rút gọn, đầy đủ, lỗi trường `price`) bằng `HttpClient` + `JsonElement`.
   - Kèm `requests.http` (9 ca kiểm thử) và bảng phá thử 6 ca.

2. **[`GraphqlSubmissionSystem/`](./GraphqlSubmissionSystem/)** *(Phần 3 — EduSubmit GraphQL)*:
   - Áp dụng GraphQL vào hệ thống bài tập và lượt nộp **EduSubmit** (`POST /graphql` trên cổng `5000`), tách lớp `SimpleGraphqlExecutor.cs`, có trường tính ra `submissionCount` và **BT1 `maxPoints`**.
   - Giữ điểm cuối REST `GET /api/assignments` để so sánh payload (`638 byte` của REST so với `189 byte` của GraphQL, tiết kiệm `70.4%` băng thông).
   - Máy khách Console chạy truy vấn cho 2 màn hình (danh sách SV & bảng điều khiển GV), BT1 `maxPoints`, ca lỗi `score`, đo byte và **BT3** benchmark 10 lần gọi.
   - Kèm `requests.http` (13 ca kiểm thử) và `README.md` (5 câu hỏi thiết kế, giải thích kỹ thuật `Dictionary`/`JsonElement`, BT4 SDL, bảng phá thử 8 ca).

---

## Kiểm tra nhanh toàn bộ Bài 4

```powershell
# Biên dịch hai solution
dotnet build "F:\Code_demo\Bai4\BookGraphql\BookGraphql.slnx"
dotnet build "F:\Code_demo\Bai4\GraphqlSubmissionSystem\GraphqlSubmissionSystem.slnx"
```

Chi tiết cách chạy từng phần và kết quả kiểm thử thực tế xem tại:
- [BookGraphql/README.md](./BookGraphql/README.md)
- [GraphqlSubmissionSystem/README.md](./GraphqlSubmissionSystem/README.md)
