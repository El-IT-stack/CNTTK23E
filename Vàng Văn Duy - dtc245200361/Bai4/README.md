# BÀI 4 – REST VÀ GRAPHQL

Project mô phỏng EduSubmit, gồm API có endpoint REST để đối chiếu và GraphQL endpoint xử lý truy vấn, cùng console client gọi hai truy vấn cho màn hình danh sách và chi tiết.

## 1. Cấu trúc

```text
Bai4/
├── GraphqlSubmissionSystem.slnx
├── requests.http
├── README.md
└── src/
    ├── Submission.GraphqlApi/
    │   ├── Program.cs
    │   └── SimpleGraphqlExecutor.cs
    └── Submission.GraphqlClient/
        └── Program.cs
```

Yêu cầu: Windows 10/11 và .NET SDK 10.0. Không cần cài gói NuGet ngoài SDK.

## 2. Chạy API

Từ PowerShell tại thư mục `Bai4`:

```powershell
dotnet restore .\GraphqlSubmissionSystem.slnx
dotnet build .\GraphqlSubmissionSystem.slnx
dotnet run --project .\src\Submission.GraphqlApi --urls http://localhost:5000
```

API có:

- `POST /graphql`: nhận JSON `{ "query": "..." }`; thành công trả `{ "data": ... }`, truy vấn sai trả HTTP 400 kèm `{ "errors": [...] }`.
- `GET /api/assignments` và `GET /api/assignments/{id}`: REST trả dữ liệu đầy đủ để so sánh kích thước payload.
- Hai assignment mẫu và các submission liên quan; `submissionCount` được tính từ danh sách submissions.

## 3. Chạy client

Mở terminal thứ hai tại `Bai4`:

```powershell
dotnet run --project .\src\Submission.GraphqlClient -- http://localhost:5000
```

Client gọi GraphQL cho hai màn hình (danh sách và chi tiết), cố ý gửi một truy vấn sai để quan sát lỗi, rồi so sánh số byte của phản hồi REST và GraphQL tương ứng. Kích thước phụ thuộc dữ liệu và định dạng JSON trả về.

## 4. Phạm vi GraphQL mô phỏng

Để tập trung vào cách chọn dữ liệu, `SimpleGraphqlExecutor` hỗ trợ một tập con dễ đọc của cú pháp GraphQL:

- Operation `query` hoặc query shorthand `{ ... }`.
- Root field `assignments` và `assignment(id: INT)`.
- Trường Assignment: `id`, `title`, `description`, `dueDate`, `isOpen`, `maxPoints`, `submissionCount`, `submissions`.
- Trường Submission: `id`, `studentCode`, `submittedAt`, `status`.
- Field lạ, argument sai, lỗi cú pháp và selection set thiếu đều trả lỗi có thông báo; `assignment` không tồn tại trả `null`.

Đây là executor học tập, không phải GraphQL server đầy đủ: chưa hỗ trợ mutation, variables, alias, fragments hoặc directives.

### REST và GraphQL

REST thường trả một cấu trúc response đã định trước; màn hình chỉ cần vài thuộc tính vẫn có thể nhận dữ liệu thừa. GraphQL cho phía gọi chọn các field cần dùng và lồng `submissions` trong truy vấn chi tiết. Điều này có thể giảm payload, nhưng số byte thực tế cần được đo với cùng dữ liệu và được in ra bởi client; GraphQL không mặc nhiên luôn nhỏ hơn REST.

### Bài tập 1 – thêm `maxPoints`

Trường `maxPoints` đã được thêm vào dữ liệu Assignment mẫu, REST response và resolver GraphQL. Thử gửi:

```graphql
{ assignment(id: 1) { title maxPoints } }
```

Kết quả cần có `maxPoints` trong object `assignment`.

## 5. Kiểm tra request và thử phá

Mở `requests.http` bằng VS Code với REST Client và gửi từng request. Có chín ca, gồm kiểm tra API, REST list/detail, truy vấn GraphQL hợp lệ, selection tối giản, assignment không tồn tại, field lạ, cú pháp thiếu ngoặc và body thiếu `query`.

| Ca thử | Kết quả mong đợi |
|---|---|
| Chỉ chọn `id`, `title` | Chỉ trả về các field được yêu cầu |
| Thêm `submissionCount` | Giá trị đếm khớp số submission thuộc assignment |
| Chọn `submissions { studentCode status }` | Trả submission lồng nhau, không kèm field không chọn |
| `assignment(id: 999)` | `data.assignment` là `null` |
| Field không tồn tại | HTTP 400 và danh sách `errors` có thông báo |
| Thiếu dấu ngoặc đóng | HTTP 400 và lỗi cú pháp |
| Body thiếu `query` | HTTP 400 và chỉ rõ query là bắt buộc |
| Dùng mutation/variables/alias | Bị từ chối vì ngoài phạm vi executor |

Ghi lại dự đoán, kết quả chạy thật và giải thích khi làm báo cáo; không ghi kết quả chưa tự kiểm chứng.
