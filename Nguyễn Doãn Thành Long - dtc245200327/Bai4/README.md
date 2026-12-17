# Bài 4: Kỹ thuật lập trình cơ bản với GraphQL (.NET 10, ASP.NET Core Minimal API)

## 1. Thông tin sinh viên
- **Họ và tên:** Nguyễn Doãn Thành Long
- **MSSV:** `dtc245200327`
- **Lớp:** `CNTTK23E`
- **Môn học:** Phát triển ứng dụng phân tán

---

## 2. Cấu trúc thư mục `Bai4/`

Dự án hoàn toàn tự cài đặt bộ xử lý truy vấn GraphQL bằng C# thuần (Regex + `Dictionary<string, object?>` + `System.Text.Json`), **không** cài thêm thư viện GraphQL bên ngoài (như Hot Chocolate hay GraphQL.NET).

```text
Bai4/
├── README.md
├── anh/                                         # Ảnh minh chứng biên dịch, chạy thực tế & đo dung lượng
│   ├── book-api.png
│   ├── book-build.png
│   ├── book-client-error.png
│   ├── book-client-full.png
│   ├── book-client.png
│   ├── edusubmit-api.png
│   ├── edusubmit-benchmark.png
│   ├── edusubmit-build.png
│   ├── edusubmit-client-dashboard.png
│   ├── edusubmit-client-error.png
│   └── edusubmit-client.png
├── BookGraphql/                                 # Phần 2: Ví dụ cơ bản BookGraphql (cổng 5200)
│   ├── .gitignore
│   ├── BookGraphql.sln
│   ├── requests.http
│   └── src/
│       ├── BookGraphql.Api/
│       │   ├── Properties/launchSettings.json
│       │   ├── appsettings.json
│       │   ├── BookGraphql.Api.csproj
│       │   └── Program.cs
│       └── BookGraphql.Client/
│           ├── BookGraphql.Client.csproj
│           └── Program.cs
└── GraphqlSubmissionSystem/                     # Phần 3 + BT1 (maxPoints): EduSubmit (cổng 5000)
    ├── .gitignore
    ├── GraphqlSubmissionSystem.sln
    ├── requests.http
    └── src/
        ├── Submission.GraphqlApi/
        │   ├── Properties/launchSettings.json
        │   ├── appsettings.json
        │   ├── Program.cs
        │   ├── SimpleGraphqlExecutor.cs
        │   └── Submission.GraphqlApi.csproj
        └── Submission.GraphqlClient/
            ├── Program.cs
            └── Submission.GraphqlClient.csproj
```

---

## 3. Hướng dẫn chạy & Kết quả chạy thực tế

### 3.1. Phần 2 — `BookGraphql` (cổng `5200`)

Biên dịch solution:
```powershell
cd BookGraphql
dotnet build BookGraphql.sln
```

Chạy server và client trên 2 terminal:
```powershell
# Terminal 1: Khởi chạy API tại http://localhost:5200
dotnet run --project src/BookGraphql.Api

# Terminal 2: Chạy Console Client
dotnet run --project src/BookGraphql.Client
```

Kiểm thử REST Client qua tệp `BookGraphql/requests.http` (`@host = http://localhost:5200`):
- `GET /` trả về `200 OK`: `{"service":"BookGraphqlApi","graphqlEndpoint":"/graphql"}`.
- Truy vấn rút gọn (`id title`) và truy vấn đủ 5 trường (`id title author year genre`) trả về `200 OK`, không có khóa `hasErrors` thừa trong JSON.
- Các ca lỗi (`price`, `Title`, `book(id: 3)`, `query` rỗng) trả về `400 Bad Request`; `GET /graphql` trả về `405 Method Not Allowed`; `POST /graphql` thiếu `Content-Type` trả về `415 Unsupported Media Type`.

#### Kết quả chạy thực tế `BookGraphql`

![Biên dịch BookGraphql thành công](anh/book-build.png)

![Khởi chạy BookGraphql.Api trên cổng 5200](anh/book-api.png)

![BookGraphql.Client chạy truy vấn rút gọn id và title](anh/book-client.png)

![BookGraphql.Client chạy truy vấn đầy đủ 5 trường](anh/book-client-full.png)

![BookGraphql.Client xử lý lỗi 400 với trường price](anh/book-client-error.png)

### 3.2. Phần 3 + BT1 (`maxPoints`) — `GraphqlSubmissionSystem` (cổng `5000`)

Biên dịch solution:
```powershell
cd GraphqlSubmissionSystem
dotnet build GraphqlSubmissionSystem.sln
```

Chạy server và client trên 2 terminal:
```powershell
# Terminal 1: Khởi chạy API tại http://localhost:5000
dotnet run --project src/Submission.GraphqlApi

# Terminal 2: Chạy Console Client (kèm benchmark dung lượng byte REST vs GraphQL)
dotnet run --project src/Submission.GraphqlClient
```

#### Kết quả chạy thực tế `GraphqlSubmissionSystem` (`http://localhost:5000`)

![Biên dịch GraphqlSubmissionSystem thành công](anh/edusubmit-build.png)

![Khởi chạy Submission.GraphqlApi trên cổng 5000](anh/edusubmit-api.png)

1. **Màn hình danh sách sinh viên (`id`, `title`, `isOpen`, `maxPoints` — đã tích hợp BT1):**
```json
{
  "assignments": [
    {
      "id": 1,
      "title": "Bai tap REST API",
      "isOpen": true,
      "maxPoints": 10
    },
    {
      "id": 2,
      "title": "Bai tap SignalR",
      "isOpen": true,
      "maxPoints": 10
    },
    {
      "id": 3,
      "title": "Bai tap GraphQL",
      "isOpen": false,
      "maxPoints": 10
    }
  ]
}
```

![Kết quả màn hình danh sách sinh viên có maxPoints](anh/edusubmit-client.png)

2. **Bảng điều khiển giảng viên (`id`, `title`, `dueDate`, `submissionCount`):**
```json
{
  "assignments": [
    {
      "id": 1,
      "title": "Bai tap REST API",
      "dueDate": "2026-03-15",
      "submissionCount": 2
    },
    {
      "id": 2,
      "title": "Bai tap SignalR",
      "dueDate": "2026-03-22",
      "submissionCount": 1
    },
    {
      "id": 3,
      "title": "Bai tap GraphQL",
      "dueDate": "2026-03-29",
      "submissionCount": 0
    }
  ]
}
```

![Kết quả bảng điều khiển giảng viên có submissionCount](anh/edusubmit-client-dashboard.png)

3. **Truy vấn lỗi (`id`, `score`):**
```text
Loi 400: Truong khong ho tro: score. Cac truong ho tro: id, title, description, dueDate, isOpen, maxPoints, submissionCount
```

![Kết quả xử lý lỗi 400 với trường score](anh/edusubmit-client-error.png)

4. **Đo so sánh dung lượng phản hồi (cho màn hình danh sách `id`, `title`, `isOpen`):**

| Phương thức | Endpoint / Truy vấn | Kích thước thực tế |
| --- | --- | ---: |
| REST | `GET /api/assignments` (trả đủ mọi trường và mảng `submissions`) | **618 bytes** |
| GraphQL | `POST /graphql` với `{ assignments { id title isOpen } }` | **189 bytes** |
| **Chênh lệch** | **Tiết kiệm băng thông** | **429 bytes (69.4%)** |

![Kết quả đo so sánh dung lượng REST và GraphQL trên cổng 5000](anh/edusubmit-benchmark.png)

---

## 4. Trả lời 5 câu hỏi thiết kế EduSubmit GraphQL

1. **Màn hình cần trường nào?**
   - **Màn hình danh sách bài tập (Sinh viên):** Chỉ cần `id`, `title`, `isOpen`, `maxPoints` (hoặc tối giản `id`, `title`, `isOpen`) để hiển thị danh sách, trạng thái còn hạn nộp và thang điểm tối đa; không cần tải `description` dài hay mảng `submissions`.
   - **Màn hình bảng điều khiển (Giảng viên):** Chỉ cần `id`, `title`, `dueDate`, `submissionCount` để theo dõi hạn nộp và tổng số bài đã nộp trên mỗi bài tập.
2. **Kiểu và quan hệ là gì?**
   - Thực thể trung tâm là `Assignment` gồm các trường `id`, `title`, `description`, `dueDate`, `isOpen`, `maxPoints` và danh sách `Submission` (`studentCode`, `status`).
   - Trong phạm vi bản GraphQL tối giản của Bài 4, quan hệ 1–nhiều giữa `Assignment` và `Submission` được tổng hợp thành trường tính toán `submissionCount` (`assignment.Submissions.Count`) thay vì mở rộng truy vấn lồng nhau.
3. **Điểm vào ở đâu?**
   - Điểm vào GraphQL duy nhất là `POST /graphql` nhận thân JSON `{ "query": "..." }`, hỗ trợ gốc truy vấn `assignments { ... }`.
   - Hệ thống giữ thêm `GET /` (kiểm tra dịch vụ) và `GET /api/assignments` (endpoint REST đối chứng để đo kích thước payload).
4. **Resolver lấy dữ liệu từ đâu?**
   - `SimpleGraphqlExecutor` nhận danh sách `assignments` lưu trong bộ nhớ (In-Memory) được khởi tạo một lần trong `Program.cs`.
   - Bộ phân giải mức đối tượng `ShapeAssignment` đọc từng `Assignment`, lấy đúng các trường được yêu cầu, định dạng `dueDate` theo `"yyyy-MM-dd"` và tính `submissionCount` từ `assignment.Submissions.Count`.
5. **Lỗi và giới hạn?**
   - Kiểm tra 3 nấc: (1) chuỗi truy vấn rỗng/khoảng trắng, (2) không khớp mẫu `assignments { ... }`, (3) có tên trường ngoài tập `id, title, description, dueDate, isOpen, maxPoints, submissionCount` theo `StringComparer.Ordinal`. Mọi lỗi đều trả `400 Bad Request` kèm mảng `errors`.
   - Giới hạn hiện tại của bộ phân tích Regex tự viết: chưa hỗ trợ truyền tham số (argument như `assignment(id: 1)`), chưa hỗ trợ truy vấn lồng (`submissions { status }`), chưa hỗ trợ alias, fragment, mutation hay introspection.

---

## 5. Giải thích kỹ thuật

### 5.1. Vì sao phía Server dùng `Dictionary<string, object?>` trong `ShapeBook` / `ShapeAssignment` mà không dùng DTO cố định?
- Một `class` hoặc `record` DTO cố định luôn có tập thuộc tính cố định lúc biên dịch. Khi `System.Text.Json` tuần tự hóa DTO đó, mọi thuộc tính đều được xuất ra JSON (hoặc mang giá trị `null`/`0`/`false` nếu không gán), dẫn đến tình trạng vẫn gửi thừa khóa hoặc không phân biệt được giữa trường không hỏi và trường có giá trị rỗng.
- Dùng `Dictionary<string, object?>` cho phép thêm động **chính xác** những khóa xuất hiện trong `requestedFields`. Trường nào client không yêu cầu sẽ hoàn toàn không tồn tại trong JSON trả về, thể hiện đúng bản chất chọn trường linh hoạt và giảm dung lượng truyền tải của GraphQL.

### 5.2. Vì sao phía Client dùng `JsonElement?` để đọc `Data` thay vì deserialize vào class/record cố định?
- Mỗi màn hình (sinh viên, giảng viên, thống kê nhanh) gửi một truy vấn với tập trường khác nhau. Nếu dùng một model cố định ở client để deserialize, các trường không truy vấn sẽ âm thầm nhận giá trị mặc định (`0`, `false`, `null`), dễ gây hiểu nhầm dữ liệu thật trên giao diện.
- Đọc `Data` bằng `JsonElement?` cho phép client giữ nguyên cấu trúc JSON động mà server trả về, dễ dàng in kiểm tra hoặc truy xuất đúng những khóa có mặt trong phản hồi mà không cần tạo riêng nhiều class DTO cho từng truy vấn.

### 5.3. Lập luận chọn REST hay GraphQL cho từng chức năng của hệ thống EduSubmit
- **Nên dùng GraphQL cho các luồng đọc / tổng hợp dữ liệu đa màn hình:**
  - Danh sách bài tập cho sinh viên (`id`, `title`, `isOpen`, `maxPoints`).
  - Bảng điều khiển giảng viên (`id`, `title`, `dueDate`, `submissionCount`).
  - Các giao diện mobile hoặc màn hình tóm tắt cần giảm tối đa dung lượng mạng (thực nghiệm giảm từ `618 bytes` xuống `189 bytes`, tiết kiệm `69.4%`).
- **Nên dùng REST (kết hợp SignalR khi cần real-time) cho các luồng nghiệp vụ đặc thù:**
  - Nộp bài tập kèm tệp tin (`POST /api/submissions` với `multipart/form-data`) hoặc tải file bài làm: REST xử lý upload/download nhị phân tự nhiên hơn GraphQL JSON.
  - Cập nhật trạng thái chấm bài / thao tác CRUD tài nguyên đơn lẻ (`PUT`, `PATCH`, `DELETE`) và tận dụng HTTP caching (`GET` với `ETag`/`Cache-Control`).
  - Đẩy trạng thái xử lý bài nộp theo thời gian thực (`received` -> `processing` -> `graded`): dùng SignalR/WebSocket thay cho truy vấn kéo (polling).

---

## 6. Bảng phá thử (`GraphqlSubmissionSystem` trên `http://localhost:5000`)

| Thao tác | Dự đoán trước khi chạy | Kết quả chạy thật | Giải thích |
| --- | --- | --- | --- |
| `POST /graphql` sai hoa thường: `{"query": "{ assignments { Title } }"}` | `400 Bad Request`, báo lỗi trường `Title` không hợp lệ. | `400 Bad Request` — `{"data":null,"errors":["Truong khong ho tro: Title. Cac truong ho tro: id, title, description, dueDate, isOpen, maxPoints, submissionCount"]}` | Regex có `IgnoreCase` nên vẫn tách được `Title`, nhưng bước kiểm tra trường dùng `StringComparer.Ordinal` (phân biệt hoa thường) nên từ chối `Title` vì khác `title`. |
| `POST /graphql` truy vấn lồng: `{"query": "{ assignments { title submissions { status } } }"}` | `400 Bad Request`, báo lỗi cú pháp truy vấn không hợp lệ. | `400 Bad Request` — `{"data":null,"errors":["Truy van can co dang: query { assignments { id title } }."]}` | Regex `@"assignments\s*\{\s*(?<fields>[A-Za-z\s]+?)\s*\}"` chỉ chấp nhận chữ cái và khoảng trắng bên trong `{ ... }`. Ký tự `{` của `submissions { status }` làm Regex không khớp, trả về danh sách trường rỗng và rơi vào kiểm tra nấc 2. |
| `POST /graphql` có argument: `{"query": "{ assignment(id: 1) { title } }"}` | `400 Bad Request`, báo lỗi cú pháp truy vấn. | `400 Bad Request` — `{"data":null,"errors":["Truy van can co dang: query { assignments { id title } }."]}` | Bộ phân giải hiện tại chỉ nhận tên gốc `assignments` đi liền `{ ... }`, không hỗ trợ dạng số ít `assignment` hay cặp tham số `(id: 1)`, nên `ParseAssignmentFields` trả rỗng và báo lỗi nấc 2. |
| `POST /graphql` trùng trường: `{"query": "{ assignments { id id title } }"}` | `200 OK`, mỗi phần tử chỉ có 1 khóa `id` và 1 khóa `title`. | `200 OK` — `{"data":{"assignments":[{"id":1,"title":"Bai tap REST API"},{"id":2,"title":"Bai tap SignalR"},{"id":3,"title":"Bai tap GraphQL"}]},"errors":null}` | `ParseAssignmentFields` gọi `.Distinct(StringComparer.Ordinal)` trước khi chuyển sang `ShapeAssignment`, nên trường `id` bị lặp được gộp thành duy nhất một lần và không gây lỗi trùng khóa `Dictionary`. |
| `POST /graphql` thiếu header `Content-Type` (chỉ gửi raw body JSON) | `415 Unsupported Media Type`. | `415 Unsupported Media Type` (body rỗng) | ASP.NET Core Minimal API khi bind tham số `(GraphqlRequest request)` từ body yêu cầu `Content-Type` là JSON (`application/json`). Thiếu header này khiến framework từ chối trước khi vào handler. |
| `GET /graphql` | `405 Method Not Allowed`. | `405 Method Not Allowed` (body rỗng) | Route `/graphql` chỉ được ánh xạ qua `app.MapPost("/graphql", ...)`. Endpoint routing của ASP.NET Core nhận ra đường dẫn tồn tại nhưng sai HTTP method nên trả mã `405`. |
| `POST /graphql` trường lạ: `{"query": "{ assignments { id score } }"}` | `400 Bad Request`, liệt kê trường `score` không hỗ trợ. | `400 Bad Request` — `{"data":null,"errors":["Truong khong ho tro: score. Cac truong ho tro: id, title, description, dueDate, isOpen, maxPoints, submissionCount"]}` | `requestedFields.Except(SupportedAssignmentFields, StringComparer.Ordinal)` phát hiện `score` không nằm trong 7 trường được phép nên chặn ở nấc 3. |
| `POST /graphql` thân rỗng: `{"query": ""}` | `400 Bad Request`, báo lỗi truy vấn rỗng. | `400 Bad Request` — `{"data":null,"errors":["Truy van GraphQL khong duoc rong."]}` | `string.IsNullOrWhiteSpace(query)` bắt ngay ở nấc 1 của `SimpleGraphqlExecutor.Execute`, trả lỗi rõ ràng mà không cần chạy Regex. |

**Minh chứng xử lý truy vấn lỗi từ Console Client (`400 Bad Request` với trường không hỗ trợ):**

![Minh chứng phá thử trường score trả về 400 Bad Request](anh/edusubmit-client-error.png)
