# EduSubmit GraphQL

Ứng dụng ASP.NET Core/.NET 10 minh họa REST và một GraphQL executor tối giản
tự viết. Không cài thư viện GraphQL bên ngoài.

## Chạy bằng PowerShell

Mở hai terminal. Terminal thứ nhất chạy API:

```powershell
Set-Location C:\Bai4\EduSubmit
dotnet build .\GraphqlSubmissionSystem.slnx
dotnet run --project .\Submission.GraphqlApi\Submission.GraphqlApi.csproj --urls http://localhost:5000
```

Terminal thứ hai chạy client:

```powershell
Set-Location C:\Bai4\EduSubmit
dotnet run --project .\Submission.GraphqlClient\Submission.GraphqlClient.csproj -- http://localhost:5000/
```

`GET /` hiển thị thông tin service. `GET /api/assignments` trả danh sách REST
đầy đủ, gồm cả `description` và các `submissions`. GraphQL dùng
`POST /graphql` với body JSON:

```json
{
  "query": "query { assignments { id title isOpen } }"
}
```

Executor chỉ nhận một selection `assignments` với danh sách trường phẳng, phân
tách bằng khoảng trắng. Các trường hợp lệ: `id`, `title`, `description`,
`dueDate`, `isOpen`, `submissionCount`. `submissionCount` được tính trực tiếp
bằng `assignment.Submissions.Count`. Trường không hỗ trợ, query rỗng hoặc cú
pháp ngoài tập con này trả HTTP 400 với `errors`; nested selection, arguments,
variables và aliases chưa được hỗ trợ. Client gửi hai query hợp lệ và một query
có `score`; lỗi GraphQL được in ra và chương trình tiếp tục.

## Thiết kế

1. **Trường nào?**
   - Danh sách sinh viên: `id`, `title`, `isOpen`.
   - Bảng điều khiển giảng viên: `id`, `title`, `dueDate`, `submissionCount`.
2. **Kieu va quan he?**
   - `Assignment` gồm `id`, `title`, `description`, `dueDate`, `isOpen` và danh
     sách `Submissions`.
   - `Submission` gồm `studentCode` và `status`.
   - Một assignment có nhiều submission.
3. **Điểm vào?**
   - `POST /graphql` là điểm truy vấn duy nhất.
   - Query gốc trong bài thực hành tên là `assignments` và không nhận argument.
   - REST `GET /api/assignments` vẫn được giữ để so sánh kích thước và minh họa
     các thao tác tài nguyên cũ.
4. **Resolver?**
   - Các trường dữ liệu được lấy trực tiếp từ `Assignment`.
   - `dueDate` được format thành chuỗi `yyyy-MM-dd`.
   - `submissionCount` được resolver tính bằng `assignment.Submissions.Count`.
5. **Lỗi?**
   - Query rỗng, sai định dạng và trường không hỗ trợ đều trả HTTP 400 cùng
     mảng `errors`.
   - Query hợp lệ trả HTTP 200 cùng object `data`.

`Dictionary<string, object?>` được dùng trong `SimpleGraphqlExecutor` và
`ShapeAssignment` vì hình dạng JSON do truy vấn tự quyết định: khóa chỉ được
thêm khi trường tương ứng được máy khách yêu cầu. Client dùng `JsonElement`
vì máy khách không biết trước DTO JSON nào do từng truy vấn tạo ra; cách này
cho phép đọc object `data` linh hoạt mà không cần ép thành một model cố định.

EduSubmit dùng REST cho thao tác tài nguyên rõ ràng và cần hợp đồng cố định;
dùng GraphQL cho màn hình cần tập trường linh hoạt. Không thay thế REST bằng
GraphQL, mà hai cơ chế giao tiếp cùng tồn tại cho các nhu cầu khác nhau.

## Bài 6 - RabbitMQ và Worker

Bài 6 nằm trong thư mục [Bai6](Bai6/). Solution
`Bai6/AsyncQueueSubmissionSystem.slnx` gồm API producer, hợp đồng và Grading
Worker consumer. API trả `202 Accepted`, đẩy `GradingJobMessage` vào queue
RabbitMQ và worker chấm ở nền bằng ACK/NACK. Xem hướng dẫn, BT1-BT4 và bảng
phá thử trong [Bai6/README.md](Bai6/README.md).

## Đo kích thước phản hồi thật

Client đo `Length` của byte array nhận trực tiếp từ response body của REST GET
và GraphQL POST cho màn hình danh sách (`id`, `title`, `isOpen`), không tính
header HTTP hay request body. Kết quả chạy thực tế với ba assignment mẫu:

| Request | Response body |
|---|---:|
| REST `GET /api/assignments` | 607 bytes |
| GraphQL `POST /graphql` (`id`, `title`, `isOpen`) | 175 bytes |
| GraphQL giảm so với REST | 71.2% |

Đây là số đo của dữ liệu mẫu hiện tại; client tự tính lại khi chạy và không
hard-code các con số này.

## Requests và bảng phá thử

Mở `requests.http` bằng REST Client trong VS Code. Các ca dưới đây đã được gửi
đến API đang chạy tại `http://localhost:5000`:

| # | Thao tác | Dự đoán | Kết quả thật | Giải thích |
|---:|---|---|---|---|
| 1 | Query danh sách SV: `assignments { id title isOpen }` | HTTP 200; chỉ có 3 trường được chọn | HTTP 200; mỗi assignment có đúng `id`, `title`, `isOpen` | `ShapeAssignment` chỉ đưa các trường yêu cầu vào JSON. |
| 2 | Query bảng GV: `assignments { id title dueDate submissionCount }` | HTTP 200; số lượt nộp là 2, 1, 0 | HTTP 200; `submissionCount` lần lượt là 2, 1, 0 | Resolver tính từ `Submissions.Count`. |
| 3 | Query trường `score` | HTTP 400 và `errors` | HTTP 400, `{"errors":["Truong khong ho tro: score."]}` | `score` không thuộc danh sách trường hỗ trợ. |
| 4 | Query rỗng | HTTP 400 và `errors` | HTTP 400, `{"errors":["Truy van GraphQL khong duoc rong."]}` | Bị từ chối ở bước kiểm tra đầu tiên. |
| 5 | Thiếu dấu `}` cuối | HTTP 400 và `errors` | HTTP 400, `{"errors":["Truy van khong dung dinh dang. Dung: query { assignments { id title } }."]}` | Regex neo toàn chuỗi không chấp nhận cú pháp thiếu. |
| 6 | Nested selection `submissions { status }` | HTTP 400 và `errors` | HTTP 400, cùng lỗi định dạng query | Executor chỉ hỗ trợ danh sách trường phẳng. |
| 7 | POST với `Content-Type: text/plain` | HTTP 415 | HTTP 415 | Endpoint model binding yêu cầu JSON. |
| 8 | `GET /graphql` | HTTP 405 | HTTP 405 | GraphQL chỉ được ánh xạ bằng POST. |

## Build và chạy thử

`dotnet build .\GraphqlSubmissionSystem.slnx` thành công với 0 cảnh báo và
0 lỗi. API và client đã được chạy riêng; cả hai truy vấn hợp lệ trả HTTP 200,
query `score` trả HTTP 400 có `errors`, và client hiển thị lỗi mà không crash.
Kết quả API, số byte và các lỗi ở bảng trên đều được lấy từ lần chạy thực tế.

## Ảnh đề bài Bài 4 – BookGraphQL mở rộng

![Ảnh đề bài viết tay](../BookGraphql/assets/bai-4-book-graphql.png)

![Phần A – lọc sách theo thể loại Web](../BookGraphql/assets/bai-4-phan-a.png)

![Phần B – truy vấn sách theo ID và biến](../BookGraphql/assets/bai-4-phan-b.png)

![Phần C – mutation thêm sách](../BookGraphql/assets/bai-4-phan-c.png)
