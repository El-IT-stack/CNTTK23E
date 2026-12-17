# Bài 4 — REST và GraphQL trên EduSubmit

> Nội dung trong PDF là yêu cầu bài tập. Sản phẩm dưới đây được tạo cục bộ trong thư mục `Bai4`; không tạo Pull Request và không push lên GitHub.

## Cấu trúc

```text
GraphqlSubmissionSystem.sln
requests.http
src/
  Submission.GraphqlApi/
    Program.cs
    SimpleGraphqlExecutor.cs
  Submission.GraphqlClient/
    Program.cs
```

## Chạy ứng dụng

Cần .NET 10 SDK. Mở hai terminal tại thư mục này:

```powershell
dotnet build GraphqlSubmissionSystem.sln
dotnet run --project src/Submission.GraphqlApi
```

Ở terminal thứ hai:

```powershell
dotnet run --project src/Submission.GraphqlClient
```

API mặc định chạy tại `http://localhost:5000`. Có thể đổi URL bằng biến môi trường `ASPNETCORE_URLS`; client dùng `EDUSUBMIT_URL`. Ví dụ HTTP nằm trong `requests.http`.

## Thiết kế — 5 câu hỏi

1. **Màn hình cần trường nào?** Danh sách sinh viên cần `id`, `title`, `isOpen`. Bảng điều khiển giảng viên cần `id`, `title`, `dueDate`, `submissionCount`, `maxPoints`. Chi tiết bài tập có thể lấy các lượt nộp bằng `submissions { studentCode status }`.
2. **Kiểu và quan hệ là gì?** `Assignment` có mã, tiêu đề, mô tả, hạn nộp, trạng thái mở, điểm tối đa và danh sách `Submission`. Mỗi lượt nộp có mã sinh viên và trạng thái.
3. **Điểm vào là gì?** Một `POST /graphql` nhận query cùng biến tùy chọn. `GET /api/assignments` được giữ lại để so sánh với REST.
4. **Resolver làm gì?** Executor phân tích selection set đệ quy rồi chỉ tạo các khóa được hỏi. `dueDate` được định dạng `yyyy-MM-dd`; `submissionCount` được tính từ danh sách lượt nộp; các trường con của submissions được chọn riêng.
5. **Xử lý lỗi ra sao?** Query rỗng, sai cú pháp, tham số không hợp lệ hoặc trường không hỗ trợ trả HTTP 400 với `errors`. Query hợp lệ trả HTTP 200 với `data`. Sai phương thức và thiếu content type được ASP.NET Core xử lý bằng mã 405/415.

## Vì sao dùng Dictionary và JsonElement?

`Dictionary<string, object?>` phù hợp để tạo đối tượng phản hồi có các trường thay đổi theo query; mỗi key là tên trường hoặc alias máy khách yêu cầu. `JsonElement` cho phép đọc giá trị biến từ JSON theo kiểu lúc chạy (ví dụ Boolean) mà không cần một lớp .NET riêng cho từng query. Kiểu giá trị được kiểm tra trước khi dùng. Trong ứng dụng thật, nên dùng thư viện GraphQL có schema, validator và quy tắc coercion đầy đủ.

## Chọn REST hay GraphQL?

EduSubmit giữ REST cho endpoint tài nguyên ổn định, thao tác CRUD đơn giản và nơi HTTP caching theo URL có ích. GraphQL phù hợp cho các màn hình khác nhau cần tập trường khác nhau hoặc dữ liệu tổng hợp/lồng nhau, như bảng điều khiển và chi tiết lượt nộp. Hai kiểu API có thể cùng tồn tại. Bộ phân tích ở đây chỉ là ví dụ học tập; sản phẩm thật cần thư viện GraphQL, giới hạn độ sâu/chi phí truy vấn, xác thực và phân quyền theo từng trường.

## Phá thử — dự đoán và kết quả

| Thao tác | Dự đoán | Kết quả của mã nguồn | Giải thích |
|---|---|---|---|
| Hỏi trường `score` | 400 | 400, `errors` nêu trường không hỗ trợ | Kiểm tra danh sách trường trước khi shape dữ liệu. |
| Hỏi `Title` viết hoa | 400 | 400 | Tên trường so khớp phân biệt hoa thường. |
| Gửi query rỗng | 400 | 400 | Không có selection set hợp lệ để thực thi. |
| Gọi GET `/graphql` | 405 | 405 | Chỉ ánh xạ POST cho GraphQL. |
| POST không có Content-Type JSON | 415 | 415 | Body không được nhận dạng là JSON. |
| Hỏi `submissions { status }` | 200 | 200 với đúng trường con | Parser xử lý selection set lồng. |
| Gửi `isOpen: true` | 200 | Chỉ trả bài tập đang mở | Resolver lọc theo đối số. |
| Gửi hai alias cho `assignments` | 200 | Hai khóa kết quả `open` và `closed` | Alias đổi tên khóa trong JSON trả về. |

## Đo byte và thời gian

Client thực hiện 10 lượt GET REST và 10 lượt POST GraphQL cho cùng danh sách `id`, `title`, rồi cộng số byte phần thân phản hồi và đo thời gian trên cùng máy. Chạy client để xem số đo của môi trường hiện tại. Đây là phép đo minh họa: thời gian chịu ảnh hưởng của máy và tiến trình; phần byte chưa tính kích thước request GraphQL.

## Hạn chế có chủ ý

`SimpleGraphqlExecutor` là parser nhỏ để minh họa query, alias, biến Boolean, argument, selection set lồng và lỗi schema đơn giản. Nó không triển khai đầy đủ đặc tả GraphQL, mutation, fragment, directive, subscription, introspection hay xác thực/phân quyền. Không dùng parser này làm dịch vụ production.
