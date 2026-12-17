# Phần 3: EduSubmit GraphQL (`GraphqlSubmissionSystem`) — Mốc trước 21h

Áp dụng GraphQL vào hệ thống nộp bài **EduSubmit**: cùng một điểm cuối `POST /graphql` phục vụ đồng thời màn hình danh sách gọn cho sinh viên và bảng điều khiển cho giảng viên (có trường tính động `submissionCount` và trường `maxPoints`).

## 1. Cấu trúc thư mục

```text
EduSubmit/
├── GraphqlSubmissionSystem.slnx
├── requests.http                        # 15 ca kiểm thử (GET /, REST, GraphQL hợp lệ, BT1 & 8 ca Phá thử)
├── README.md
└── src/
    ├── Submission.GraphqlApi/           # Máy chủ cổng 5000
    │   ├── Program.cs                   # Khởi tạo dữ liệu mẫu, GET /, GET /api/assignments, POST /graphql
    │   └── SimpleGraphqlExecutor.cs     # Bộ thực thi kiểm tra 3 nấc + resolver ShapeAssignment
    └── Submission.GraphqlClient/        # Máy khách gửi truy vấn & đo so sánh số byte REST vs GraphQL
        └── Program.cs
```

## 2. Thiết kế (Trả lời 5 câu hỏi thiết kế GraphQL cho EduSubmit)

1. **① Màn hình cần trường nào?**
   - **Màn hình danh sách bài tập (Sinh viên)**: `id`, `title`, `isOpen`.
   - **Bảng điều khiển (Giảng viên)**: `id`, `title`, `dueDate`, `submissionCount` (và `maxPoints` ở Bài tập 1).
2. **② Kiểu và quan hệ là gì?**
   - Kiểu `Assignment { id: ID!, title: String!, description: String, dueDate: String!, isOpen: Boolean!, submissionCount: Int!, maxPoints: Int! }`; một `Assignment` chứa danh sách nhiều `Submission` (`studentCode`, `status`).
3. **③ Điểm vào ở đâu?**
   - Trường gốc `Query.assignments` thông qua điểm cuối HTTP duy nhất `POST /graphql`.
4. **④ Resolver lấy dữ liệu từ đâu?**
   - 5 trường `id`, `title`, `description`, `isOpen`, `maxPoints` đọc trực tiếp thuộc tính của `record Assignment` trong bộ nhớ.
   - Trường `dueDate` chuyển đổi từ `DateOnly` sang chuỗi định dạng `"yyyy-MM-dd"`.
   - Trường `submissionCount` không lưu sẵn mà do resolver tính động bằng `assignment.Submissions.Count`.
5. **⑤ Lỗi và giới hạn?**
   - Truy vấn rỗng, sai dạng `assignments { ... }`, hoặc yêu cầu trường không nằm trong lược đồ → trả `HTTP 400 Bad Request` kèm mảng `errors` nêu rõ nguyên nhân (`data: null`).
   - Truy vấn hợp lệ → trả `HTTP 200 OK` kèm đối tượng `data`.

## 3. Giải thích kỹ thuật

### Vì sao dùng `Dictionary<string, object?>` ở máy chủ và `JsonElement` ở máy khách?
- **Phía máy chủ (`Dictionary<string, object?>`)**: Nếu trả trực tiếp `record Assignment`, bộ tuần tự hóa JSON sẽ luôn xuất toàn bộ các thuộc tính của lớp (hoặc gán `null`), gây truy xuất thừa (*over-fetching*). Khi dùng `Dictionary<string, object?>` trong `ShapeAssignment`, chỉ những trường có mặt trong `requestedFields` mới được đưa vào từ điển — các trường không hỏi hoàn toàn không xuất hiện trong chuỗi JSON trả về.
- **Phía máy khách (`JsonElement? Data`)**: Cùng gọi vào `/graphql`, mỗi màn hình gửi một truy vấn khác nhau nên cấu trúc JSON nhận về thay đổi linh hoạt theo truy vấn. `JsonElement` của `System.Text.Json` cho phép đọc cây JSON động mà không cần tạo một lớp DTO cố định cho từng màn hình.

### Chọn REST hay GraphQL cho EduSubmit?
- **Kết hợp cả hai theo nhu cầu thực tế của máy khách (không bỏ REST)**:
  - **Giữ REST** cho các thao tác cốt lõi có hợp đồng cố định, rõ ràng hoặc tải tệp nhị phân: tạo bài tập mới (`POST /api/assignments`), tải lên tệp bài nộp `.zip` (`multipart/form-data`), đọc trạng thái đơn lẻ có tận dụng bộ nhớ đệm HTTP (`ETag`, `Cache-Control`).
  - **Dùng GraphQL** cho các màn hình đọc dữ liệu tổng hợp/đa nền tảng: danh sách gọn trên điện thoại sinh viên (giảm dung lượng byte) và bảng điều khiển giảng viên cần kết hợp thông tin bài tập, số lượt nộp, tỉ lệ chấm và sinh viên trễ hạn chỉ trong **1 lượt đi–về**.

## 4. Hướng dẫn chạy & Kết quả chạy thực tế

**Terminal 1 — Máy chủ (`Submission.GraphqlApi`):**
```powershell
dotnet run --project src/Submission.GraphqlApi --urls http://localhost:5000
```

**Terminal 2 — Máy khách (`Submission.GraphqlClient`):**
```powershell
# Chạy 3 truy vấn chuẩn + so sánh byte REST/GraphQL:
dotnet run --project src/Submission.GraphqlClient -- http://localhost:5000

# Chạy kèm Bài tập 1 (maxPoints) và Bài tập 3 (đo hiệu năng 10 lần gọi):
dotnet run --project src/Submission.GraphqlClient -- http://localhost:5000 --bt
```

### Số liệu so sánh thực tế REST và GraphQL
- **Màn hình danh sách bài tập (3 bài tập mẫu)**:
  - `REST GET /api/assignments`: **637 byte** (gửi toàn bộ các trường và mảng `submissions`).
  - `GraphQL POST /graphql` (`id`, `title`, `isOpen`): **189 byte**.
  - **Kết luận**: GraphQL nhẹ hơn REST **70,3%**.
- **Bài tập 3 — Đo 10 lần gọi liên tiếp lấy `(id, title)`**:
  - `10 lần REST GET /api/assignments`: **6 370 byte** | **3,10 ms**
  - `10 lần GraphQL POST /graphql`: **1 460 byte** | **4,16 ms**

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

Truy van loi - truong khong ho tro
----------------------------------
Loi 400: Truong khong ho tro: score.

So sanh kich thuoc phan hoi cho man hinh danh sach
--------------------------------------------------
REST    GET  /api/assignments : 637 byte (du moi truong)
GraphQL POST /graphql         : 189 byte (id, title, isOpen)
=> GraphQL nhe hon REST 70,3%
```

## 5. Bảng Phá thử `EduSubmit` (Đủ 8 ca thí nghiệm)

| # | Thao tác (`requests.http`) | Dự đoán của em | Kết quả thật (đã chạy trên cổng 5000) | Giải thích |
|---|---|---|---|---|
| 1 | `{ assignments { Title } }` | `400 Bad Request` vì `"Title"` viết hoa chữ `T` không khớp `"title"` | `400 Bad Request` — `{"data":null,"errors":["Truong khong ho tro: Title."]}` | Phép trừ tập hợp `.Except(..., StringComparer.Ordinal)` phân biệt chữ hoa – chữ thường. |
| 2 | `{ assignments { title submissions { status } } }` | `400 Bad Request` vì Regex chỉ nhận chữ cái và khoảng trắng bên trong `{ }` | `400 Bad Request` — `{"data":null,"errors":["Truy van can co dang: query { assignments { id title } }."]}` | Bản cơ bản chưa hỗ trợ truy vấn lồng nhiều cấp `{ }` (cần parser đệ quy). |
| 3 | `{ assignment(id: 1) { title } }` | `400 Bad Request` vì không khớp mẫu `assignments { ... }` | `400 Bad Request` — `{"data":null,"errors":["Truy van can co dang: query { assignments { id title } }."]}` | Bản cơ bản chưa hỗ trợ tham số (`argument`) và trường đơn `assignment`. |
| 4 | `{ assignments { id id title } }` | `200 OK`, mỗi phần tử JSON chỉ có một khóa `"id"` duy nhất | `200 OK` — `{"data":{"assignments":[{"id":1,"title":"Bai tap REST API"},...]},"errors":null}` | Hàm `.Distinct(StringComparer.Ordinal)` loại bỏ các trường trùng lặp khi tách chuỗi. |
| 5 | `query { banana { id } assignments { id } }` | `200 OK`, trả về `assignments` bình thường và bỏ qua khối `banana` | `200 OK` — `{"data":{"assignments":[{"id":1},{"id":2},{"id":3}]},"errors":null}` | Regex chỉ dò tìm mẫu `assignments { ... }`; minh họa lý do dự án thực tế cần dùng thư viện parser chuẩn như Hot Chocolate. |
| 6 | `POST` thiếu header `Content-Type` | `415 Unsupported Media Type` | `415 Unsupported Media Type` (thân rỗng) | Model binding của ASP.NET Core đòi hỏi `Content-Type: application/json`. |
| 7 | `GET /graphql?query={assignments{id}}` | `405 Method Not Allowed` | `405 Method Not Allowed` (thân rỗng) | Điểm cuối `/graphql` chỉ được đăng ký bằng `MapPost`, không hỗ trợ `GET`. |
| 8 | Thân `{"q": "{ assignments { id } }"}` | `400 Bad Request` báo truy vấn không được rỗng | `400 Bad Request` — `{"data":null,"errors":["Truy van GraphQL khong duoc rong."]}` | Sai tên khóa JSON (`"q"` thay vì `"query"`) làm `request.Query` nhận giá trị `null`, bị chặn ở nấc 1. |


## 6. Bài tập 4 (BT4): Lược đồ SDL cho Bảng điều khiển giảng viên

```graphql
type Student {
  code: String!
  fullName: String!
}

type Assignment {
  id: ID!
  title: String!
  dueDate: String!
  submissionCount: Int!       # Tổng số lượt nộp
  gradedRate: Float!          # Tỉ lệ bài đã chấm (0.0 .. 1.0)
  lateStudents: [Student!]!   # Danh sách sinh viên nộp trễ hạn
}

type Query {
  dashboard(courseId: ID!): [Assignment!]!
}

# Truy vấn một lượt duy nhất cho toàn bộ màn hình giảng viên:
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
