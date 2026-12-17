# Bài 4: Các kiểu API phía máy khách — REST và GraphQL

Báo cáo thực hành môn **Phát triển ứng dụng phân tán**, bao gồm cả hai phần thực hành theo lộ trình Bài 4:
1. **Phần 2 (`BookGraphql`)**: Tự xây dựng máy chủ GraphQL tối giản và máy khách Console trên cổng `5200`.
2. **Phần 3 (`GraphqlSubmissionSystem` — EduSubmit GraphQL)**: Áp dụng GraphQL vào hệ thống nộp bài EduSubmit trên cổng `5000`, kèm điểm cuối REST `/api/assignments` để so sánh kích thước phản hồi, hiệu năng và bài tập cuối chương (`BT1`–`BT4`).

---

## 1. Cấu trúc thư mục

```text
Bai4/
├── README.md
├── image.png
├── BookGraphql/
│   ├── .gitignore
│   ├── BookGraphql.slnx
│   ├── requests.http
│   └── src/
│       ├── BookGraphql.Api/
│       │   ├── Program.cs
│       │   └── Properties/launchSettings.json   # http://localhost:5200
│       └── BookGraphql.Client/
│           └── Program.cs
└── GraphqlSubmissionSystem/
    ├── .gitignore
    ├── GraphqlSubmissionSystem.slnx
    ├── README.md
    ├── requests.http
    └── src/
        ├── Submission.GraphqlApi/
        │   ├── Program.cs
        │   ├── SimpleGraphqlExecutor.cs
        │   └── Properties/launchSettings.json   # http://localhost:5000
        └── Submission.GraphqlClient/
            └── Program.cs
```

---

## 2. Hướng dẫn chạy thử

Yêu cầu hệ thống: **.NET 10 SDK** (`dotnet --version` kiểm tra đạt `10.0.403`).

### A. Chạy `BookGraphql` (cổng `5200`)

Terminal 1 (Máy chủ):
```powershell
cd BookGraphql
dotnet run --project src/BookGraphql.Api --urls http://localhost:5200
```

Terminal 2 (Máy khách):
```powershell
cd BookGraphql
dotnet run --project src/BookGraphql.Client -- http://localhost:5200
```

### B. Chạy `GraphqlSubmissionSystem` — EduSubmit (cổng `5000`)

Terminal 1 (Máy chủ):
```powershell
cd GraphqlSubmissionSystem
dotnet run --project src/Submission.GraphqlApi --urls http://localhost:5000
```

Terminal 2 (Máy khách):
```powershell
cd GraphqlSubmissionSystem
dotnet run --project src/Submission.GraphqlClient -- http://localhost:5000
```

Có thể mở [BookGraphql/requests.http](./BookGraphql/requests.http) (9 ca) và [GraphqlSubmissionSystem/requests.http](./GraphqlSubmissionSystem/requests.http) (13 ca) bằng extension **REST Client** trong VS Code để gửi từng yêu cầu HTTP trực tiếp.

---

## 3. Thiết kế hệ thống EduSubmit GraphQL (5 câu hỏi thiết kế)

1. **Màn hình cần trường nào?**
   - **Danh sách bài tập (Sinh viên / Mobile):** chỉ cần `id`, `title`, `isOpen`.
   - **Bảng điều khiển giảng viên:** cần `id`, `title`, `dueDate`, `submissionCount`.
   - **Bài tập mở rộng (BT1):** truy vấn thêm `maxPoints` (`id`, `title`, `maxPoints`).

2. **Kiểu dữ liệu và quan hệ là gì?**
   - Cài đặt C#: `record Assignment(int Id, string Title, string Description, DateOnly DueDate, bool IsOpen, List<Submission> Submissions, int MaxPoints)` và `record Submission(string StudentCode, string Status)`.
   - Lược đồ SDL tương ứng:
     ```graphql
     type Assignment {
       id: ID!
       title: String!
       description: String
       dueDate: String
       isOpen: Boolean!
       submissionCount: Int!
       maxPoints: Int!
     }

     type Query {
       assignments: [Assignment!]!
     }
     ```
   - Quan hệ: một `Assignment` có nhiều `Submission` (`List<Submission>`).

3. **Điểm vào (Entry point) ở đâu?**
   - Điểm vào đọc dữ liệu: `Query.assignments`.
   - Điểm cuối HTTP duy nhất cho GraphQL: `POST /graphql` nhận thân JSON `{ "query": "..." }`.
   - Ngoài ra có thêm `GET /` (thông tin dịch vụ) và `GET /api/assignments` (kiểu REST trả đủ trường để đo so sánh).

4. **Resolver lấy dữ liệu từ đâu?**
   - Lớp `SimpleGraphqlExecutor` giữ danh sách `List<Assignment>` trong bộ nhớ.
   - Hàm `ShapeAssignment` đóng vai trò bộ phân giải mức đối tượng:
     - 5 trường đọc thẳng thuộc tính: `id`, `title`, `description`, `isOpen`, `maxPoints`.
     - Trường định dạng: `dueDate` chuyển `DateOnly` sang chuỗi `"yyyy-MM-dd"`.
     - Trường tính ra: `submissionCount` tính từ `assignment.Submissions.Count` (máy khách không cần tải cả mảng `submissions` về tự đếm).

5. **Lỗi và giới hạn xử lý như thế nào?**
   - Kiểm tra tuần tự 3 nấc trước khi chạm tới resolver:
     1. Truy vấn rỗng / thiếu khóa `query` → `400 Bad Request` (`"Truy van GraphQL khong duoc rong."`).
     2. Không khớp cú pháp `assignments { ... }` → `400 Bad Request` (`"Truy van can co dang: query { assignments { id title } }."`).
     3. Có trường ngoài `SupportedAssignmentFields` → `400 Bad Request` (`"Truong khong ho tro: ..."`).
   - Hợp lệ → `200 OK` kèm `{ "data": { "assignments": [...] }, "errors": null }`.

---

## 4. Giải thích kỹ thuật & Lựa chọn kiến trúc

- **Vì sao dùng `Dictionary<string, object?>` trong `ShapeBook` / `ShapeAssignment`?**
  - Một `record` hoặc `class` C# cố định khi tuần tự hóa sang JSON luôn xuất ra toàn bộ thuộc tính (gây over-fetching hoặc dư nhiều trường `null`).
  - `Dictionary<string, object?>` chỉ nạp đúng những khóa mà máy khách yêu cầu trong `requestedFields`, giúp hình dạng JSON trả về khớp hoàn toàn với câu truy vấn.

- **Vì sao máy khách dùng `JsonElement?` trong `GraphqlResponse`?**
  - Cùng một điểm cuối `POST /graphql`, mỗi màn hình gửi một truy vấn khác nhau (lúc 3 trường, lúc 4 trường). Máy khách không thể dùng một DTO cố định cho mọi hình dạng JSON trả về.
  - `JsonElement?` cho phép đọc linh hoạt mọi cấu trúc JSON động bên trong khóa `data` sau khi đã kiểm tra mã trạng thái HTTP và mảng `errors`.

- **Vì sao gắn `[JsonIgnore]` cho thuộc tính `HasErrors`?**
  - Chuẩn phản hồi GraphQL chỉ gồm khóa `data` và `errors`. Nếu không gắn `[JsonIgnore]`, `System.Text.Json` sẽ xuất thừa `"hasErrors": false` (hoặc `true`) vào JSON phản hồi.

- **Chọn REST hay GraphQL cho EduSubmit?**
  - **Giữ REST** cho các thao tác cốt lõi có hợp đồng cố định và ranh giới tài nguyên rõ: tạo bài tập (`POST`), nộp bài / tải tệp (`POST multipart`), đọc trạng thái một lượt nộp cụ thể hoặc tận dụng bộ nhớ đệm HTTP (`ETag`, `Cache-Control`, CDN).
  - **Dùng GraphQL** cho các màn hình tổng hợp nhiều tổ hợp dữ liệu khác nhau như **bảng điều khiển giảng viên** hoặc **danh sách rút gọn trên thiết bị di động** cần giảm băng thông và số lượt đi–về (round-trip).
  - Kết hợp cả hai trong cùng một ứng dụng ASP.NET Core (cùng chia sẻ kho dữ liệu trong bộ nhớ) giúp tận dụng ưu điểm của từng kiểu API.

---

## 5. Kết quả chạy thực tế

### A. Kết quả chạy `BookGraphql`

![Kết quả chạy BookGraphql](./image.png)

### B. Kết quả chạy `GraphqlSubmissionSystem` (đo thật trên cổng `5000`)

```text
Truy van gon cho danh sach bai tap
----------------------------------
{
  "assignments": [
    { "id": 1, "title": "Bai tap REST API", "isOpen": true },
    { "id": 2, "title": "Bai tap SignalR", "isOpen": true },
    { "id": 3, "title": "Bai tap GraphQL", "isOpen": false }
  ]
}

Truy van cho bang dieu khien giang vien
---------------------------------------
{
  "assignments": [
    { "id": 1, "title": "Bai tap REST API", "dueDate": "2026-03-15", "submissionCount": 2 },
    { "id": 2, "title": "Bai tap SignalR", "dueDate": "2026-03-22", "submissionCount": 1 },
    { "id": 3, "title": "Bai tap GraphQL", "dueDate": "2026-03-29", "submissionCount": 0 }
  ]
}

BT1 - Truy van kem maxPoints
----------------------------
{
  "assignments": [
    { "id": 1, "title": "Bai tap REST API", "maxPoints": 10 },
    { "id": 2, "title": "Bai tap SignalR", "maxPoints": 10 },
    { "id": 3, "title": "Bai tap GraphQL", "maxPoints": 10 }
  ]
}

Truy van loi - truong khong ho tro
----------------------------------
Loi 400: Truong khong ho tro: score.

So sanh kich thuoc phan hoi cho man hinh danh sach
--------------------------------------------------
REST    GET  /api/assignments : 637 byte (du moi truong)
GraphQL POST /graphql         : 189 byte (id, title, isOpen)
Tiet kiem                     : 70.3%

BT3 - Do hieu nang 10 lan goi (id, title)
-----------------------------------------
REST    GET  /api/assignments (x10): 6370 byte | 4.75 ms
GraphQL POST /graphql         (x10): 1460 byte | 6.14 ms
```

**Nhận xét BT3:** GraphQL tiết kiệm ~4,36 lần dung lượng truyền tải (`1460 byte` so với `6370 byte`) vì không gửi `description`, `dueDate`, `submissions`, `maxPoints`. Khi chạy trên cùng máy (`localhost`) không có độ trễ mạng, thời gian xấp xỉ nhau (GraphQL nhỉnh hơn chút do bước Regex phân tích truy vấn); trên mạng di động chậm, lượng byte nhỏ hơn giúp giảm đáng kể thời gian tải.

---

## 6. Thí nghiệm phá thử

### A. Phá thử `BookGraphql` (`http://localhost:5200`)

| Thao tác | Dự đoán trước khi chạy | Kết quả thật (đã chạy) | Giải thích |
| :--- | :--- | :--- | :--- |
| Truy vấn `{ books { Title } }` | Lỗi không tìm thấy trường do viết hoa chữ `T` | `400 Bad Request` — `{"data":null,"errors":["Truong khong ho tro: Title"]}` | So sánh tên trường dùng `StringComparer.Ordinal` (phân biệt hoa/thường). |
| `{ book(id: 3) { title } }` | Lỗi sai cú pháp truy vấn | `400 Bad Request` — `{"data":null,"errors":["Truy van can co dang: query { books { id title } }"]}` | Bộ phân tích Regex tối giản chỉ khớp `books { ... }`, chưa hỗ trợ `book` hoặc argument. |
| Thân `{ "query": "" }` | Server từ chối vì chuỗi truy vấn rỗng | `400 Bad Request` — `{"data":null,"errors":["Truy van GraphQL khong duoc rong."]}` | Bị chặn ở nấc 1 (`string.IsNullOrWhiteSpace`) trong `ExecuteQuery`. |
| `GET /graphql` | Báo lỗi sai phương thức HTTP | `405 Method Not Allowed` | Máy chủ chỉ ánh xạ `app.MapPost("/graphql", ...)`, không có `MapGet`. |
| `POST /graphql` bỏ header `Content-Type` | Server không hiểu định dạng thân yêu cầu | `415 Unsupported Media Type` | Minimal API yêu cầu `Content-Type: application/json` để bind `GraphqlRequest`. |
| Tắt máy chủ rồi chạy máy khách | Máy khách báo lỗi kết nối từ chối | Bắt `HttpRequestException`, in lỗi và kết thúc an toàn (`RC: 0`) | Hai tiến trình độc lập giao tiếp qua HTTP; khi cổng `5200` đóng, kết nối bị từ chối. |

### B. Phá thử `GraphqlSubmissionSystem` (`http://localhost:5000`)

| Thao tác | Dự đoán trước khi chạy | Kết quả thật (đã chạy) | Giải thích |
| :--- | :--- | :--- | :--- |
| `{ assignments { Title } }` | Lỗi vì sai chữ hoa ở đầu `Title` | `400 Bad Request` — `{"data":null,"errors":["Truong khong ho tro: Title."]}` | `SupportedAssignmentFields` kiểm tra bằng `StringComparer.Ordinal`. |
| `{ assignments { title submissions { status } } }` | Lỗi vì Regex không hỗ trợ dấu `{ }` lồng | `400 Bad Request` — `{"data":null,"errors":["Truy van can co dang: query { assignments { id title } }."]}` | Bản học tập dùng Regex phẳng nên chưa hỗ trợ truy vấn lồng (BT2). |
| `{ assignments { id id title } }` | Trả về `id` một lần, không bị lặp khóa JSON | `200 OK` — mỗi bài tập chỉ có `"id"` và `"title"` (`146 bytes`) | `ParseAssignmentFields` gọi `.Distinct(StringComparer.Ordinal)` để loại trùng. |
| `POST /graphql` thiếu `Content-Type` | Từ chối kiểu nội dung không hợp lệ | `415 Unsupported Media Type` | Minimal API cần `application/json` để đọc `GraphqlRequest`. |
| `GET /graphql?query=...` | Sai phương thức HTTP | `405 Method Not Allowed` | Chỉ ánh xạ `MapPost("/graphql", ...)`. |
| Thân `{ "q": "query { assignments { id title } }" }` | Lỗi truy vấn rỗng vì sai tên khóa JSON | `400 Bad Request` — `{"data":null,"errors":["Truy van GraphQL khong duoc rong."]}` | Thuộc tính `Query` trong `GraphqlRequest(string? Query)` nhận `null` nên bị chặn ở nấc 1. |
| Tắt máy chủ rồi chạy `Submission.GraphqlClient` | Máy khách bắt ngoại lệ mạng, không sập | In thông báo lỗi kết nối/timeout, dừng gọn với mã thoát `0` | Có `try/catch` xử lý ngoại lệ HTTP ở `SendGraphqlQueryAsync`. |

---

## 7. Bài tập BT4 — Lược đồ SDL cho Bảng điều khiển giảng viên

```graphql
type Assignment {
  id: ID!
  title: String!
  dueDate: String!
  submissionCount: Int!
  gradedRate: Float!        # Tỉ lệ bài đã chấm (0..1)
  lateStudents: [Student!]! # Danh sách sinh viên trễ hạn
}

type Student {
  code: String!
  fullName: String!
}

type Query {
  dashboard(courseId: ID!): [Assignment!]!
}
```

Truy vấn minh họa cho màn hình bảng điều khiển lấy đủ dữ liệu trong **1 lượt gọi**:
```graphql
query {
  dashboard(courseId: "PTUDPT") {
    title
    submissionCount
    gradedRate
    lateStudents {
      code
      fullName
    }
  }
}
```
