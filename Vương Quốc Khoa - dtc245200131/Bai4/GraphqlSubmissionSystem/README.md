# GraphqlSubmissionSystem — EduSubmit GraphQL (Bài 4 - Phần 3)

Áp dụng GraphQL vào hệ thống quản lý bài tập và lượt nộp **EduSubmit** (.NET 10, ASP.NET Core Minimal API), cho phép cùng một điểm cuối `POST /graphql` phục vụ nhiều màn hình với hình dạng JSON khác nhau, đồng thời giữ lại `GET /api/assignments` để đo và đối chiếu hiện tượng over-fetching của REST.

---

## 1. Cấu trúc thư mục

```text
GraphqlSubmissionSystem/
├─ GraphqlSubmissionSystem.slnx
├─ .gitignore
├─ requests.http
├─ README.md
└─ src/
   ├─ Submission.GraphqlApi/
   │  ├─ Properties/launchSettings.json   (cổng mặc định http://localhost:5000)
   │  ├─ Submission.GraphqlApi.csproj
   │  ├─ SimpleGraphqlExecutor.cs         (Lược đồ thu nhỏ, kiểm tra 3 nấc, ShapeAssignment, BT1 maxPoints)
   │  └─ Program.cs                       (Dữ liệu mẫu, GET /, GET /api/assignments, POST /graphql)
   └─ Submission.GraphqlClient/
      ├─ Submission.GraphqlClient.csproj
      └─ Program.cs                       (2 màn hình + BT1 + ca lỗi + đo byte + BT3 benchmark 10 lần)
```

---

## 2. Hướng dẫn biên dịch và chạy

### Biên dịch Solution
```powershell
dotnet build GraphqlSubmissionSystem.slnx
```

### Terminal 1 — Chạy máy chủ (cổng 5000)
```powershell
dotnet run --project src/Submission.GraphqlApi --urls http://localhost:5000
```

### Terminal 2 — Chạy máy khách
```powershell
dotnet run --project src/Submission.GraphqlClient -- http://localhost:5000
```

---

## 3. Thiết kế — Trả lời 5 câu hỏi thiết kế cho EduSubmit

1. **Màn hình cần trường nào?**
   - **Màn hình danh sách sinh viên (gọn):** chỉ cần `id`, `title`, `isOpen`.
   - **Màn hình bảng điều khiển giảng viên:** cần `id`, `title`, `dueDate`, `submissionCount`.
   - **Màn hình bài tập mở rộng (BT1):** cần thêm `id`, `title`, `maxPoints`.
2. **Kiểu và quan hệ là gì?**
   - Kiểu `Assignment`: `{ id: ID!, title: String!, description: String, dueDate: String, isOpen: Boolean!, maxPoints: Int!, submissionCount: Int! }`.
   - Quan hệ: một `Assignment` có danh sách `List<Submission>` (`studentCode`, `status`).
3. **Điểm vào ở đâu?**
   - Điểm vào đọc dữ liệu: `Query.assignments` thông qua điểm cuối duy nhất `POST /graphql`.
4. **Resolver lấy dữ liệu từ đâu?**
   - Các trường `id`, `title`, `description`, `isOpen`, `maxPoints` đọc trực tiếp từ thuộc tính của `Assignment` trong bộ nhớ.
   - `dueDate` định dạng từ `DateOnly` sang chuỗi `"yyyy-MM-dd"`.
   - `submissionCount` là trường tính ra từ `assignment.Submissions.Count` để máy khách không phải tải cả mảng `submissions` về tự đếm.
5. **Lỗi và giới hạn?**
   - Truy vấn rỗng, sai dạng `query { assignments { ... } }`, hoặc hỏi trường không nằm trong `SupportedAssignmentFields` đều bị từ chối trước khi trả dữ liệu với mã `400 Bad Request` và thân `{ "data": null, "errors": [...] }`.
   - Truy vấn hợp lệ trả về `200 OK` với `{ "data": { "assignments": [...] }, "errors": null }`.

---

## 4. Giải thích kỹ thuật

### Vì sao dùng `Dictionary<string, object?>` ở máy chủ (`ShapeAssignment`)?
- Trong `REST` truyền thống, máy chủ trả về `record Assignment` cố định nên `System.Text.Json` luôn tuần tự hóa toàn bộ mọi thuộc tính public của record.
- Trong `GraphQL`, số lượng và tên các trường trả về phụ thuộc vào từng truy vấn của máy khách (màn hình này hỏi 3 trường, màn hình kia hỏi 4 trường).
- Khi dùng `Dictionary<string, object?>` trong `ShapeAssignment`, khóa nào được máy khách yêu cầu mới được đưa vào từ điển. Trường không được hỏi sẽ **không xuất hiện trong JSON** (thay vì bị xuất hiện với giá trị `null`), đảm bảo đúng nguyên tắc GraphQL và giảm dung lượng payload.

### Vì sao dùng `JsonElement` ở máy khách (`GraphqlResponse`)?
- Vì mỗi truy vấn GraphQL tạo ra một hình dạng JSON khác nhau ở phần `data`, nếu ép buộc tạo một class/record DTO cố định ở phía máy khách thì mỗi màn hình lại phải khai báo một DTO riêng.
- `JsonElement? Data` trong `System.Text.Json` cho phép đọc cấu trúc JSON động ngay tại thời điểm chạy mà không cần tạo DTO cố định theo từng truy vấn, giúp một hàm `SendGraphqlQueryAsync` dùng chung được cho mọi truy vấn.

### Chọn REST hay GraphQL cho EduSubmit?
- **Không bỏ REST để thay thế hoàn toàn bằng GraphQL**, mà **kết hợp cả hai đúng chỗ**:
  - **Giữ REST (`/api/...`)** cho các thao tác cốt lõi, hợp đồng cố định và cần bộ nhớ đệm HTTP theo URL hoặc ghi dữ liệu (ví dụ: tạo bài tập, nộp bài `POST /api/assignments/{id}/submissions`, đọc chi tiết 1 lượt nộp).
  - **Dùng GraphQL (`POST /graphql`)** cho các màn hình đọc tổng hợp có nhiều biến thể hiển thị (danh sách gọn cho điện thoại sinh viên, bảng điều khiển giảng viên, ứng dụng di động cần tiết kiệm băng thông và giảm số lượt gọi mạng).

---

## 5. Kết quả chạy thực tế

Kết quả chạy thật `Submission.GraphqlClient` đối với `Submission.GraphqlApi` trên `http://localhost:5000`:

```text
Truy van gon cho danh sach bai tap
----------------------------------
{
  "assignments": [
    {
      "id": 1,
      "title": "Bai tap REST API",
      "isOpen": true
    },
    {
      "id": 2,
      "title": "Bai tap SignalR",
      "isOpen": true
    },
    {
      "id": 3,
      "title": "Bai tap GraphQL",
      "isOpen": false
    }
  ]
}

Truy van cho bang dieu khien giang vien
---------------------------------------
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

BT1 - Truy van kem truong maxPoints
-----------------------------------
{
  "assignments": [
    {
      "id": 1,
      "title": "Bai tap REST API",
      "maxPoints": 10
    },
    {
      "id": 2,
      "title": "Bai tap SignalR",
      "maxPoints": 10
    },
    {
      "id": 3,
      "title": "Bai tap GraphQL",
      "maxPoints": 10
    }
  ]
}

Truy van loi - truong khong ho tro
----------------------------------
Loi 400: Truong khong ho tro: score. Cac truong ho tro: id, title, description, dueDate, isOpen, maxPoints, submissionCount

So sanh kich thuoc phan hoi cho man hinh danh sach
--------------------------------------------------
REST    GET  /api/assignments : 638 byte (du moi truong)
GraphQL POST /graphql         : 189 byte (id, title, isOpen)
Tiet kiem bang thong          : 70.4%

BT3 - Do hieu nang 10 lan goi (id, title)
------------------------------------------
REST    GET  /api/assignments : 6380 byte | 3.85 ms
GraphQL POST /graphql         : 1460 byte | 3.94 ms
```

**Nhận xét BT3:**
- Tổng dung lượng qua mạng của GraphQL (`1460 byte`) nhỏ hơn REST (`6380 byte`) khoảng **4.37 lần** do loại bỏ `description`, `dueDate`, `isOpen`, `maxPoints` và mảng `submissions`.
- Thời gian chạy cục bộ trên cùng máy gần tương đương nhau (`3.94 ms` so với `3.85 ms`) vì không có độ trễ mạng, trong khi GraphQL tốn thêm chi phí phân tích chuỗi truy vấn Regex và dựng `Dictionary`. Khi chạy qua mạng di động/WAN chậm, phần payload nhỏ hơn giúp GraphQL nhanh hơn rõ rệt.

---

## 6. BT4 — Lược đồ SDL cho bảng điều khiển giảng viên (Thiết kế)

```graphql
type Assignment {
  id: ID!
  title: String!
  dueDate: String!
  submissionCount: Int!
  gradedRate: Float!        # Tỉ lệ đã chấm (0..1)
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

Truy vấn mẫu từ bảng điều khiển giảng viên:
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

---

## 7. Bảng phá thử EduSubmit GraphQL (8 ca kiểm thử thực tế)

| Thao tác (`requests.http`) | Dự đoán | Kết quả thật (đã chạy) | Giải thích |
| :--- | :--- | :--- | :--- |
| `{ assignments { Title } }` | Lỗi 400 vì sai chữ hoa `Title` | `400`: `"Truong khong ho tro: Title. Cac truong ho tro: ..."` | Danh sách trường được so khớp phân biệt hoa thường (`StringComparer.Ordinal`). |
| `{ assignments { title submissions { status } } }` | Lỗi 400 vì chưa hỗ trợ lồng `{ }` | `400`: `"Truy van can co dang: query { assignments { id title } }."` | Bản học tập dùng Regex phẳng `[A-Za-z\s]+?`, không phân tích được dấu `{ }` lồng bên trong. |
| `{ assignment(id: 1) { title } }` | Lỗi 400 vì chưa hỗ trợ argument | `400`: `"Truy van can co dang: query { assignments { id title } }."` | Regex tìm đúng từ khóa `assignments { ... }`, không khớp `assignment(id: 1)`. |
| `{ assignments { id id title } }` | 200 OK, chỉ trả `id` một lần | `200`: mỗi bài tập chỉ có `"id"` và `"title"` | `ParseAssignmentFields` gọi `.Distinct(StringComparer.Ordinal)` nên tự loại trường trùng. |
| `query { banana { id } assignments { id } }` | 200 OK, bỏ qua `banana` | `200`: trả về `{ "data": { "assignments": [ { "id": 1 }, ... ] } }` | Regex chỉ quét khớp nhóm `assignments { ... }`, bỏ qua phần trước đó — đây là lý do thực tế nên dùng thư viện chuẩn như Hot Chocolate. |
| `POST /graphql` với `Content-Type: text/plain` | Lỗi 415 Unsupported Media Type | `415 Unsupported Media Type` | Minimal API model binding yêu cầu `Content-Type: application/json`. |
| `GET /graphql?query={assignments{id}}` | Lỗi 405 Method Not Allowed | `405 Method Not Allowed` | Máy chủ chỉ đăng ký `MapPost("/graphql", ...)`. |
| Thân JSON sai tên khóa `{"q": "..."}` | Lỗi 400 báo truy vấn rỗng | `400`: `"Truy van GraphQL khong duoc rong."` | `GraphqlRequest.Query` không khớp khóa `"q"` nên nhận giá trị `null`, bị chặn ở nấc 1. |
