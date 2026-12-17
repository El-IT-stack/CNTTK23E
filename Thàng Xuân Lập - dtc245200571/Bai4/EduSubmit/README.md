# BÀI 4 – EDUSUBMIT GRAPHQL (MỐC TRƯỚC 21H)

## 1. Giới thiệu bài thực hành

Bài thực hành mở rộng hệ thống **EduSubmit** (quản lý bài tập `Assignment` và lượt nộp `Submission`) bằng điểm cuối GraphQL tối giản `/graphql` cài đặt trong `SimpleGraphqlExecutor.cs`, không dùng thư viện GraphQL bên ngoài.

Điểm nhấn:
- Truy vấn danh sách bài tập `assignments { ... }`, hỗ trợ trường tính toán động **`submissionCount`** do resolver `ShapeAssignment` đếm từ danh sách `submissions` khi máy khách yêu cầu.
- Máy khách `EduSubmit.Client` gửi **3 truy vấn** (2 hợp lệ + 1 gây lỗi) và đọc `errors` đúng cách.
- Đo và **so sánh số byte thực tế giữa REST (`GET /api/assignments`) và GraphQL (`POST /graphql`)** cho màn hình danh sách bài tập.
- Kiểm thử **8 ca phá thử** trong `requests.http`.

Lược đồ SDL:

```graphql
type Assignment {
    id: ID!
    title: String!
    description: String!
    isOpen: Boolean!
    submissionCount: Int!
}

type Query {
    assignments: [Assignment!]!
}
```

## 2. Công nghệ sử dụng

- **Ngôn ngữ:** C#
- **Nền tảng:** .NET 10 (`net10.0`)
- **Máy chủ:** ASP.NET Core Web (`EduSubmit.Api`) tại `http://localhost:5201`
- **Máy khách:** .NET Console Application (`EduSubmit.Client`) dùng `HttpClient`, `PostAsJsonAsync`, `JsonElement`, `JsonSerializer`
- **Executor GraphQL tối giản:** `SimpleGraphqlExecutor.cs` dùng `Regex` và kiểm tra 4 nấc

## 3. Cấu trúc thư mục

```text
EduSubmit/
├── EduSubmit.slnx
├── .gitignore
├── requests.http
├── README.md
└── src/
    ├── EduSubmit.Api/
    │   ├── Properties/
    │   │   └── launchSettings.json
    │   ├── appsettings.Development.json
    │   ├── appsettings.json
    │   ├── EduSubmit.Api.csproj
    │   ├── SimpleGraphqlExecutor.cs
    │   └── Program.cs
    └── EduSubmit.Client/
        ├── EduSubmit.Client.csproj
        └── Program.cs
```

## 4. Hướng dẫn build và chạy

### Build toàn bộ solution

```powershell
cd EduSubmit
dotnet build EduSubmit.slnx
```

### Chạy API (`http://localhost:5201`)

```powershell
dotnet run --project EduSubmit/src/EduSubmit.Api/EduSubmit.Api.csproj
```

### Chạy Console Client (mở terminal thứ hai khi API đang chạy)

```powershell
dotnet run --project EduSubmit/src/EduSubmit.Client/EduSubmit.Client.csproj
```

## 5. Kết quả chạy thực tế `EduSubmit.Client`

```text
=== 1. Truy van hop le (man hinh danh sach: id, title, submissionCount) ===
Query: query { assignments { id title submissionCount } }
HTTP 200 (OK)
Data:
{
  "assignments": [
    {
      "id": 1,
      "title": "Bai tap 1: RESTful API Co ban",
      "submissionCount": 2
    },
    {
      "id": 2,
      "title": "Bai tap 2: SignalR Realtime",
      "submissionCount": 2
    },
    {
      "id": 3,
      "title": "Bai tap 3: GraphQL Toi gian",
      "submissionCount": 1
    },
    {
      "id": 4,
      "title": "Bai tap 4: Toi uu Payload Mang",
      "submissionCount": 0
    }
  ]
}

=== 2. Truy van hop le (day du: id, title, description, isOpen, submissionCount) ===
Query: query { assignments { id title description isOpen submissionCount } }
HTTP 200 (OK)
Data:
{
  "assignments": [
    {
      "id": 1,
      "title": "Bai tap 1: RESTful API Co ban",
      "description": "Xay dung Web API quan ly danh sach bai tap va luot nop bai cua sinh vien theo chuan HTTP status code.",
      "isOpen": true,
      "submissionCount": 2
    },
    {
      "id": 2,
      "title": "Bai tap 2: SignalR Realtime",
      "description": "Thiet lap ket noi hai chieu WebSocket de day thong bao trang thai cham bai tu dong theo tung nhom submission.",
      "isOpen": true,
      "submissionCount": 2
    },
    {
      "id": 3,
      "title": "Bai tap 3: GraphQL Toi gian",
      "description": "Cai dat diem cuoi /graphql bang Regex, kiem tra 4 nac va bo phan giai ShapeAssignment tinh submissionCount.",
      "isOpen": true,
      "submissionCount": 1
    },
    {
      "id": 4,
      "title": "Bai tap 4: Toi uu Payload Mang",
      "description": "So sanh kich thuoc phan hoi giua REST API va GraphQL khi hien thi man hinh danh sach bai tap tren client.",
      "isOpen": false,
      "submissionCount": 0
    }
  ]
}

=== 3. Truy van loi (truong secretKey khong ton tai) ===
Query: query { assignments { id title secretKey } }
HTTP 400 (BadRequest)
Errors:
  - Truong khong ho tro: secretKey.

=== 4. So sanh so byte REST vs GraphQL (man hinh danh sach) ===
REST    (GET /api/assignments):                          821 bytes
GraphQL (POST /graphql - id, title, submissionCount):    299 bytes
Tiet kiem duoc:                                          522 bytes (63.58%)
```

## 6. So sánh số byte REST với GraphQL cho màn hình danh sách

Màn hình danh sách bài tập chỉ cần hiển thị `id`, `title`, `submissionCount` (không cần `description` hay `isOpen`):

| Phương thức | Endpoint / Truy vấn | Số trường trả về | Kích thước phản hồi (UTF-8) | Nhận xét |
| --- | --- | --- | --- | --- |
| REST | `GET /api/assignments` | 5 trường (`id`, `title`, `description`, `isOpen`, `submissionCount`) | **821 bytes** | Trả cố định toàn bộ DTO dù màn hình danh sách không dùng `description` và `isOpen` (over-fetching). |
| GraphQL | `POST /graphql` với `query { assignments { id title submissionCount } }` | 3 trường (`id`, `title`, `submissionCount`) | **299 bytes** | Chỉ trả đúng 3 trường màn hình danh sách cần, **giảm 522 bytes (tiết kiệm 63.58% băng thông)**. |

## 7. Bảng kiểm thử phá thử 8 ca (`requests.http`)

| Ca | Thao tác / Truy vấn | Kết quả dự đoán | Kết quả thực tế | Giải thích |
| --- | --- | --- | --- | --- |
| 1 | `query { assignments { id title submissionCount } }` | HTTP 200, chỉ trả 3 trường, `submissionCount` tính đúng `2, 2, 1, 0` | `200 (299 bytes)`: `{"data":{"assignments":[{"id":1,"title":"Bai tap 1: RESTful API Co ban","submissionCount":2}, ...]}}` | `ParseAssignmentFields` tách 3 trường; `ShapeAssignment` chỉ tính `submissionCount` khi được yêu cầu. |
| 2 | `query { assignments { id title description isOpen submissionCount } }` | HTTP 200, trả đủ 5 trường cho 4 bài tập | `200 (846 bytes)`: đủ 5 trường cho cả 4 bài tập | Tất cả 5 trường nằm trong `AllowedFields` nên trả đầy đủ dữ liệu. |
| 3 | `query { assignments { id title secretKey } }` | HTTP 400, thông báo `Truong khong ho tro: secretKey.` | `400`: `{"errors":[{"message":"Truong khong ho tro: secretKey."}]}` | Nấc 3 trong `SimpleGraphqlExecutor.ExecuteQuery` phát hiện `secretKey` không hợp lệ. |
| 4 | `{"query": ""}` | HTTP 400, thông báo lỗi query rỗng | `400`: `{"errors":[{"message":"Query khong duoc de trong."}]}` | Nấc 1 chặn chuỗi rỗng/null trước khi chạy Regex. |
| 5 | `query { submissions { id studentCode } }` | HTTP 400, lỗi sai định dạng | `400`: `{"errors":[{"message":"Truy van khong hop le. Dung dinh dang: query { assignments { id title ... } }."}]}` | Nấc 2 kiểm tra chỉ hỗ trợ root field `assignments { ... }`. |
| 6 | `query { assignments { Id SubmissionCount } }` | HTTP 400, từ chối sai chữ hoa/thường | `400`: `{"errors":[{"message":"Truong khong ho tro: Id, SubmissionCount."}]}` | GraphQL phân biệt chữ hoa/thường, SDL chỉ định nghĩa camelCase (`id`, `submissionCount`). |
| 7 | `query { assignments { id id title submissionCount submissionCount } }` | HTTP 200, tự loại bỏ trường trùng | `200 (299 bytes)`: mỗi bài tập chỉ có 3 trường `id`, `title`, `submissionCount` | `ParseAssignmentFields` dùng `.Distinct()` nên gộp các trường trùng lặp. |
| 8 | `query { assignments { id submissions { id } } }` | HTTP 400, từ chối truy vấn lồng | `400`: `{"errors":[{"message":"Truy van khong hop le. Dung dinh dang: query { assignments { id title ... } }."}]}` | Regex `[^{}]+?` không cho phép dấu ngoặc lồng bên trong `assignments { ... }` ở bản GraphQL tối giản. |
