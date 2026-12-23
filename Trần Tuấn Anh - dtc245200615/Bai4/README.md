# Bài 4 — BookGraphql và EduSubmit

Hai máy chủ ASP.NET Core tối giản và hai client console minh họa cùng cơ chế GraphQL trên hai miền dữ liệu. Dự án dùng .NET 10, không cần gói NuGet GraphQL.

## Cấu trúc

```text
Bai4/
├── BookGraphql/
│   ├── BookGraphql.slnx
│   ├── requests.http
│   └── src/BookGraphql.Api, BookGraphql.Client
├── GraphqlSubmissionSystem.slnx
├── src/Submission.GraphqlApi, Submission.GraphqlClient
├── requests.http
├── schema.graphql
├── KET_QUA_CHAY.md
└── docs/images/
```

## Chạy BookGraphql

Terminal 1:

```powershell
dotnet build BookGraphql/BookGraphql.slnx
dotnet run --project BookGraphql/src/BookGraphql.Api --launch-profile http
```

Terminal 2 — gửi truy vấn gọn, đầy đủ và sai:

```powershell
dotnet run --project BookGraphql/src/BookGraphql.Client -- http://localhost:5200/
```

API có `POST http://localhost:5200/graphql`; hợp đồng gồm `Book { id, title, author, year, genre }` và `Query.books`.

## Chạy EduSubmit GraphQL

Terminal 1:

```powershell
dotnet build GraphqlSubmissionSystem.slnx
dotnet run --project src/Submission.GraphqlApi --launch-profile http
```

Terminal 2 — gửi truy vấn danh sách sinh viên, bảng điều khiển giảng viên, truy vấn sai và BT1 `maxPoints`:

```powershell
dotnet run --project src/Submission.GraphqlClient -- http://localhost:5000/
```

API có `POST http://localhost:5000/graphql`. Schema thu gọn nằm tại [`schema.graphql`](schema.graphql).

## Cơ chế và thiết kế

Hai API dùng một URL `/graphql` cho mọi query. Executor đọc selection, kiểm tra field theo danh sách hỗ trợ rồi tạo `data`; query rỗng, sai dạng hoặc có field lạ trả HTTP 400 cùng `errors`. Client kiểm tra mã HTTP và `errors` trước khi dùng `data`.

EduSubmit áp dụng 5 câu hỏi thiết kế:

1. **Trường theo màn hình:** sinh viên cần `id`, `title`, `isOpen`; giảng viên cần `id`, `title`, `dueDate`, `submissionCount`; BT1 bổ sung `maxPoints`.
2. **Kiểu và quan hệ:** Assignment có thông tin bài tập và danh sách Submission trong bộ nhớ; `submissionCount` được resolver tính từ danh sách.
3. **Điểm vào:** `Query.assignments`, gọi qua `POST /graphql`.
4. **Resolver:** `ShapeAssignment` chỉ ánh xạ field được hỏi; `dueDate` định dạng `yyyy-MM-dd`.
5. **Lỗi:** field không hỗ trợ, query rỗng hoặc sai dạng trả 400 và `errors`.

### Vì sao dùng `Dictionary` và `JsonElement`?

API định hình mỗi Assignment bằng `Dictionary<string, object?>`, nên JSON chỉ chứa các khóa client yêu cầu thay vì một DTO cố định có mọi trường. Client dùng `JsonElement?` cho `data` vì hình dạng phản hồi thay đổi theo query.

### Chọn REST hay GraphQL?

REST phù hợp cho thao tác tài nguyên cố định, nhận tệp và tận dụng cache HTTP. GraphQL hữu ích khi nhiều màn hình cần các tập trường khác nhau hoặc cần ghép dữ liệu; hai cách có thể cùng tồn tại.

## Phá thử BookGraphql

Các dự đoán được ghi trước khi gửi request. Request đầy đủ nằm trong [`BookGraphql/requests.http`](BookGraphql/requests.http).

| Thao tác | Dự đoán | Kết quả chạy | Giải thích |
|---|---|---|---|
| `{ books { price } }` | 400 | 400 | `price` không thuộc schema. |
| `{ books { Title } }` | 400 | 400 | Field phân biệt hoa thường. |
| `{ book(id: 3) { title } }` | 400 | 400 | Bản học tập chưa hỗ trợ argument/field `book`. |
| `{"query":""}` | 400 | 400 | Query rỗng bị từ chối. |
| `GET /graphql` | 405 | 405 | Chỉ ánh xạ POST. |
| POST thiếu `Content-Type` | 415 | 415 | ASP.NET Core không bind body JSON khi thiếu media type. |

## Phá thử EduSubmit

Các dự đoán được ghi trước khi gửi request. `requests.http` có thêm kiểm tra GET `/`, hai query thành công, `maxPoints` và REST đối chiếu.

| Thao tác | Dự đoán | Kết quả chạy | Giải thích |
|---|---|---|---|
| `{ assignments { Title } }` | 400 | 400 | Field phân biệt hoa thường. |
| `{ assignments { id score } }` | 400 | 400 | `score` không có trong hợp đồng. |
| `{ assignments { title submissions { studentCode status } } }` | 400 | 400 | Bản học tập chỉ hỗ trợ field Assignment một cấp. |
| `{ assignments { id id title } }` | 200, id một lần | 200, id một lần | `Distinct` loại field trùng. |
| `{ banana { id } assignments { id } }` | 200 | 200 | Regex chỉ tìm `assignments`, bỏ qua root lạ; giới hạn của parser minh họa. |
| `GET /graphql` | 405 | 405 | Chỉ ánh xạ POST. |
| POST thiếu `Content-Type` | 415 | 415 | Model binding cần JSON media type. |
| `{"q":"query { assignments { id } }"}` | 400 | 400 | Body không có khóa `query`. |

## Đo kích thước phản hồi

Client EduSubmit đo body JSON cho REST đầy đủ và GraphQL `id`, `title`, `isOpen`. Lần chạy ngày 02/12/2026: REST **627 byte**, GraphQL **175 byte**, giảm **72,1%** trên bộ dữ liệu mẫu. Không tính header HTTP hay độ trễ mạng.

Ảnh output hai client được đặt riêng trong [KET_QUA_CHAY.md](KET_QUA_CHAY.md).

## Giới hạn

Hai executor dùng Regex để minh họa các bước nhận query, kiểm tra field, phân giải và tạo JSON; đây không phải parser GraphQL đầy đủ. Chúng chưa hỗ trợ field lồng, argument, variable, alias, mutation, subscription hoặc giới hạn độ sâu. Dự án thực tế nên dùng Hot Chocolate/GraphQL.NET và thêm giới hạn độ phức tạp.
