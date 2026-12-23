# BookGraphql

Project thực hành GraphQL cơ bản: ASP.NET Core API ở `/graphql`, client `HttpClient`, dữ liệu sách mẫu, ba truy vấn khác nhau và bài PI 4.2 mở rộng.

## 8 bước hoàn thành

1. Tạo solution chứa project API và console client.
2. Khai báo `Book` với `id`, `title`, `author`, `year`, `genre` và nạp 5 sách mẫu.
3. Nhận GraphQL request qua `POST /graphql`.
4. Parse query, selection set, đối số và bí danh.
5. Chỉ trả những trường client chọn; báo lỗi cho trường không hỗ trợ.
6. Bổ sung tra cứu theo `id` và lọc theo tác giả, thể loại, năm cho PI 4.2.
7. Client dùng `HttpClient` gửi 2 query hợp lệ và 1 query lỗi, đọc `errors`.
8. Thêm `requests.http`, PI 4.2 A/B/C, README và bảng Break-It.

## Chạy

Terminal 1:

```powershell
cd Bai4/BookGraphql
dotnet build BookGraphql.sln
dotnet run --project src/BookGraphql.Api --urls http://localhost:5200
```

Terminal 2:

```powershell
cd Bai4/BookGraphql
dotnet run --project src/BookGraphql.Client
```

Client gửi một truy vấn gọn, một truy vấn đầy đủ và một truy vấn lỗi để minh họa cách đọc `errors`. Có thể thay URL bằng đối số đầu tiên.

Các truy vấn PI 4.2 A, B, C được ghi trong [PI4.2.md](PI4.2.md) và `requests.http`.

## Schema mini được hỗ trợ

- `books(genre, author, minYear, maxYear)` trả danh sách sách đã chọn trường.
- `book(id)` tra cứu một sách; ID không tồn tại trả `null`.
- Trường: `id`, `title`, `author`, `year`, `genre`; hỗ trợ bí danh.
- Truy vấn rỗng, cú pháp sai, trường hoặc đối số không hỗ trợ trả HTTP 400 với `errors`.

Dữ liệu mẫu nằm trong bộ nhớ, không cần dịch vụ ngoài hay gói GraphQL bổ sung.

## Kết quả phá thử

Xem [BreakIt.md](BreakIt.md) để xem dự đoán và kết quả chạy thật.
