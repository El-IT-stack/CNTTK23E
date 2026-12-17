# Bài 4 — REST và GraphQL

EduSubmit là ứng dụng ASP.NET Core tối giản để so sánh REST với một GraphQL executor phục vụ mục đích học tập. Dữ liệu assignment và submission được lưu trong bộ nhớ, không cần database hay NuGet package bên ngoài.

## Cấu trúc

- `src/Submission.GraphqlApi`: API REST và GraphQL, mặc định chạy tại `http://localhost:5000`.
- `src/Submission.GraphqlClient`: console client gửi hai truy vấn GraphQL, thử truy vấn sai và đo kích thước response.
- `requests.http`: các request để kiểm tra thủ công bằng REST Client trong VS Code.

## Chạy ứng dụng

Yêu cầu .NET 10 SDK.

Terminal 1 — chạy API:

```powershell
dotnet run --project src\Submission.GraphqlApi --urls http://localhost:5000
```

Terminal 2 — chạy client:

```powershell
dotnet run --project src\Submission.GraphqlClient
```

Có thể truyền URL API khác làm đối số cho client:

```powershell
dotnet run --project src\Submission.GraphqlClient -- http://localhost:5000
```

## API

- `GET /`: thông tin API.
- `GET /api/assignments`: trả về danh sách REST đầy đủ.
- `POST /graphql`: nhận JSON `{ "query": "..." }`. Truy vấn hợp lệ trả HTTP 200 với `{ "data": ... }`; query/field không hợp lệ trả HTTP 400 với `{ "errors": [...] }`; thiếu hoặc sai `Content-Type` trả HTTP 415.

GraphQL hỗ trợ đúng danh sách assignment với các field `id`, `title`, `description`, `dueDate`, `isOpen`, `maxPoints`, `submissionCount`. `maxPoints` là phần mở rộng BT1; `dueDate` có định dạng `yyyy-MM-dd`; `submissionCount` được tính từ danh sách submission. Ví dụ:

```graphql
query LecturerDashboard {
  assignments {
    id
    title
    dueDate
    maxPoints
    submissionCount
  }
}
```

### Giới hạn parser

`SimpleGraphqlExecutor` dùng Regex và switch resolver như một bài tập minh họa, không phải GraphQL parser theo chuẩn. Chỉ hỗ trợ một truy vấn dạng `assignments { field ... }`; chưa hỗ trợ arguments, alias, fragments, nhiều root field, selection lồng nhau, mutation hay introspection. Tên field phân biệt chữ hoa/chữ thường.

## Thiết kế

1. **Vì sao giữ REST khi đã có GraphQL?** REST vẫn phù hợp cho endpoint ổn định, dễ cache và có schema tài nguyên rõ ràng. GraphQL hữu ích khi client cần chọn field cụ thể để hạn chế over-fetching. Hai cách truy cập cùng dữ liệu giúp quan sát trade-off thay vì coi GraphQL là thay thế bắt buộc.
2. **Vì sao dùng `Dictionary` cho kết quả?** Tập field do client yêu cầu thay đổi theo query. Dictionary biểu diễn response có key động mà không cần tạo DTO riêng cho từng selection set.
3. **Vì sao đọc body bằng `JsonDocument`/`JsonElement`?** Endpoint cần kiểm tra JSON và property `query` có đúng kiểu string hay không trước khi chạy executor; `JsonElement` giữ nguyên kiểu JSON để validation tường minh.
4. **`submissionCount` được giải quyết thế nào?** Đây không phải field lưu trên Assignment; resolver đếm các submission có `AssignmentId` trùng với assignment hiện tại.
5. **Điều gì chưa phải production-ready?** Parser chỉ hiểu một lát cắt cú pháp nhỏ; chưa có schema/type validation tổng quát, variables, depth/complexity limit, authorization, persistence hay batching. Ứng dụng thật nên dùng thư viện GraphQL chuyên dụng.

## Thử nghiệm

Đo byte bên dưới là số byte UTF-8 của **response body**, không bao gồm HTTP headers. Với dữ liệu mẫu hiện tại, REST trả **534 bytes** còn truy vấn GraphQL của sinh viên trả **207 bytes** — GraphQL giảm 327 bytes (khoảng 61,2%). Client đo lại khi chạy; số liệu sẽ thay đổi theo field selection và dữ liệu.

| Thao tác | Dự đoán | Kết quả thực tế | Giải thích |
|---|---|---|---|
| `GET /api/assignments` | HTTP 200, có đủ field assignment | HTTP 200; **534 bytes** | REST trả payload đầy đủ, kể cả field client có thể không cần. |
| Query GraphQL `{ assignments { id title isOpen } }` | HTTP 200, chỉ có ba field được chọn | HTTP 200; **207 bytes** | Selection set tránh gửi description, due date, max points và submission count. |
| Query GraphQL `{ assignments { id title dueDate maxPoints submissionCount } }` | HTTP 200, ngày dạng `yyyy-MM-dd`, điểm tối đa và số submission chính xác | HTTP 200; các giá trị của ba assignment khớp dữ liệu mẫu | Field tính toán được tạo bởi resolver; `maxPoints` là số nguyên từ model. |
| Query GraphQL `{ assignments { id score } }` | HTTP 400 và danh sách `errors`, API vẫn hoạt động | HTTP 400; client hiển thị response lỗi | Field không được hỗ trợ bị từ chối rõ ràng, không làm sập client/API. |
| Query rỗng hoặc sai casing (`Title`) | HTTP 400 với thông báo validation/field | Cả hai trả HTTP 400 với `errors` | API kiểm tra request; tên GraphQL phân biệt chữ hoa/chữ thường. |
| Request không có `Content-Type` JSON | HTTP 415 | HTTP 415 khi chạy request số 8 trong `requests.http` | Endpoint yêu cầu media type JSON rõ ràng. |

## Kiểm thử thủ công

Khởi chạy API rồi mở `requests.http` bằng REST Client. File có tám trường hợp: thông tin API, REST list, hai truy vấn hợp lệ, field không hỗ trợ, query rỗng, sai casing và thiếu `Content-Type`.
