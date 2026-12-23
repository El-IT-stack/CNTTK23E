# Bài 4 – Phần 3: Áp dụng GraphQL vào EduSubmit (`GraphqlSubmissionSystem`)

- **Sinh viên thực hiện:** Trịnh Ngọc Tường
- **Mã sinh viên:** `dtc245200211`
- **Lớp:** K23.K1.D2.2627.CNTT K23E
- **Học phần:** Phát triển ứng dụng phân tán
- **Giảng viên hướng dẫn:** TS. Dương Thu Mây

---

## 1. Cấu trúc thư mục `Bai4/GraphqlSubmissionSystem`

```text
Bai4/GraphqlSubmissionSystem/
├── GraphqlSubmissionSystem.slnx
├── .gitignore
├── README.md
├── requests.http                           # 14 ca kiểm thử (REST + 2 màn hình + BT1 maxPoints + 8 ca Phá thử)
└── src/
    ├── Submission.GraphqlApi/
    │   ├── Submission.GraphqlApi.csproj
    │   ├── Program.cs                      # Dữ liệu 3 bài tập (có MaxPoints), GET /api/assignments, POST /graphql
    │   ├── SimpleGraphqlExecutor.cs        # Kiểm tra 3 nấc, ParseAssignmentFields, ShapeAssignment, submissionCount
    │   └── Properties/
    │       └── launchSettings.json         # Cấu hình cổng http://localhost:5000
    └── Submission.GraphqlClient/
        ├── Submission.GraphqlClient.csproj
        └── Program.cs                      # Gửi 3 truy vấn (2 hợp lệ + 1 lỗi) và đo byte REST vs GraphQL
```

---

## 2. Thiết kế (5 câu hỏi thiết kế GraphQL cho EduSubmit – Slide 52)

1. **① Màn hình cần trường nào?**
   - Danh sách bài tập phía sinh viên (gọn): `id`, `title`, `isOpen`.
   - Bảng điều khiển giảng viên: `id`, `title`, `dueDate`, `maxPoints`, `submissionCount`.
2. **② Kiểu và quan hệ là gì?**
   - `Assignment { id, title, description, dueDate, isOpen, maxPoints, submissionCount }`; một `Assignment` có nhiều `Submission` (`List<Submission>`).
3. **③ Điểm vào ở đâu?**
   - `Query.assignments` (không tham số trong bản giáo trình), nhận qua một điểm cuối duy nhất `POST /graphql`.
4. **④ Resolver lấy dữ liệu từ đâu?**
   - 5 trường đọc trực tiếp từ thuộc tính (`id`, `title`, `description`, `isOpen`, `maxPoints`); `dueDate` định dạng chuỗi `"yyyy-MM-dd"`; trường tính ra `submissionCount` đếm từ danh sách `Submissions.Count`.
5. **⑤ Lỗi và giới hạn thế nào?**
   - Truy vấn rỗng, sai dạng `assignments { ... }`, hoặc chứa trường không nằm trong lược đồ hỗ trợ -> trả HTTP `400 Bad Request` kèm `{ "data": null, "errors": [...] }`.
   - Truy vấn hợp lệ -> trả HTTP `200 OK` kèm `{ "data": { "assignments": [...] }, "errors": null }`.

---

## 3. Giải thích kỹ thuật (Tiêu chí Giải thích)

### 3.1. Vì sao máy chủ dùng `Dictionary<string, object?>` (`ShapeAssignment`)?
- Khi máy khách gửi truy vấn GraphQL chỉ hỏi một tập con các trường (ví dụ `{ id title isOpen }`), máy chủ không thể trả về `record Assignment` cố định vì `System.Text.Json` sẽ tuần tự hóa **toàn bộ** mọi thuộc tính (gồm cả `description`, `dueDate`, `submissions`), gây ra lỗi *over-fetching* như REST.
- Dùng `Dictionary<string, object?>` giúp bộ phân giải **chỉ đưa vào từ điển những khóa nằm trong `requestedFields`**. Các trường không được hỏi hoàn toàn **không xuất hiện trong JSON** (thậm chí không xuất hiện dưới dạng `null`), đảm bảo hình dạng JSON trả về khớp đúng với hình dạng truy vấn.

### 3.2. Vì sao máy khách dùng `JsonElement?` (`GraphqlResponse`)?
- Vì mỗi truy vấn GraphQL có thể hỏi một tập trường khác nhau từ cùng một URL `POST /graphql` (màn hình sinh viên nhận `{ id, title, isOpen }`, màn hình giảng viên nhận `{ id, title, dueDate, maxPoints, submissionCount }`), máy khách không cần tạo nhiều class DTO cứng cho từng màn hình.
- `JsonElement?` trong `System.Text.Json` cho phép đọc cấu trúc JSON động ngay sau khi đã kiểm tra `!response.IsSuccessStatusCode` và `body?.Errors`, tránh lỗi parse khi máy chủ trả `data = null` lúc có lỗi.

### 3.3. Chọn REST hay GraphQL cho EduSubmit?
EduSubmit **kết hợp cả hai** thay vì bỏ REST:
- **Giữ REST** cho các thao tác cốt lõi như tạo bài tập, nộp bài (`POST /api/assignments/{id}/submissions`), đọc chi tiết một lượt nộp (`GET /api/submissions/{id}`) vì có hợp đồng cố định, tận dụng mã trạng thái HTTP (`201 Created`, `400`, `404`) và bộ nhớ đệm HTTP (`ETag`, `Cache-Control`).
- **Thêm GraphQL (`POST /graphql`)** cho danh sách bài tập theo từng màn hình (di động sinh viên cần gọn nhẹ, bảng điều khiển giảng viên cần `dueDate`, `maxPoints`, `submissionCount`) nhằm giải quyết *over-fetching* và *under-fetching*, tiết kiệm đáng kể băng thông (~69.7%).

---

## 4. Kết quả chạy và So sánh kích thước phản hồi (Bước 6–7)

Ảnh chụp màn hình chạy thật 2 tiến trình `Submission.GraphqlApi` (cổng `5000`) và `Submission.GraphqlClient` hiển thị đủ 3 khối kết quả + phần đo byte:

![Kết quả chạy EduSubmit GraphQL 1](../anh/EduSubmit1.png)
![Kết quả chạy EduSubmit GraphQL 2](../anh/EduSubmit2.png)
![Kết quả chạy EduSubmit GraphQL 3](../anh/EduSubmit3.png)

### Kết quả đo kích thước phản hồi màn hình danh sách (chạy thật)

| Giao thức & Endpoint | Trường trả về | Kích thước phản hồi | Tỉ lệ tiết kiệm |
|---|---|---:|:---:|
| **REST** `GET /api/assignments` | Đủ mọi trường (`id`, `title`, `description`, `dueDate`, `isOpen`, `maxPoints`, `submissions`) | **624 byte** | — |
| **GraphQL** `POST /graphql` | Chỉ chọn `id`, `title`, `isOpen` | **189 byte** | **Nhẹ hơn 69.7%** |

---

## 5. Bảng Phá thử EduSubmit GraphQL – 8 ca (Bước 8 – Slide 60)

| STT | Thao tác (`requests.http`) | Dự đoán của em | Kết quả thật (đã chạy) | Giải thích |
|:---:|---|---|---|---|
| **1** | `{ assignments { Title } }` | Lỗi `400 Bad Request` vì chữ `Title` viết hoa | `400`: `"Truong khong ho tro: Title..."` | Kiểm tra tên trường dùng `StringComparer.Ordinal` nên phân biệt chữ hoa/thường. |
| **2** | `{ assignments { title submissions { status } } }` | Lỗi `400` vì bản `SimpleGraphqlExecutor` dùng Regex chưa hiểu ngoặc `{ }` lồng | `400`: `"Truy van can co dang: query { assignments { id title } }."` | Bản học tập dùng Regex 1 cấp nên chưa phân tích được truy vấn lồng (cần bộ phân tích đệ quy ở BT2). |
| **3** | `{ assignment(id: 1) { title } }` | Lỗi `400` vì chưa hỗ trợ `assignment` số ít và argument `(id: 1)` | `400`: `"Truy van can co dang: query { assignments { id title } }."` | `ParseAssignmentFields` chỉ tìm `assignments { ... }`, chưa hỗ trợ đối số. |
| **4** | `{ assignments { id id title } }` | Thành công `200 OK`, trường `id` chỉ xuất hiện 1 lần trong JSON | `200 OK`: `{"data":{"assignments":[{"id":1,"title":"Bai tap REST API"},...]}}` | Hàm `ParseAssignmentFields` gọi `.Distinct(StringComparer.Ordinal)` nên tự loại bỏ trường trùng lặp. |
| **5** | `query { banana { id } assignments { id } }` | Thành công `200 OK`, bỏ qua `banana` và chỉ trả về `assignments` | `200 OK`: `{"data":{"assignments":[{"id":1},{"id":2},{"id":3}]}}` | Regex chỉ trích xuất cụm `assignments { ... }`, bỏ qua phần khác — đây là hạn chế của Regex so với parser thư viện thật (Hot Chocolate). |
| **6** | `POST /graphql` thiếu header `Content-Type: application/json` | Lỗi `415 Unsupported Media Type` | `415 Unsupported Media Type` | ASP.NET Core model binding yêu cầu `Content-Type: application/json` khi đọc record `GraphqlRequest`. |
| **7** | `GET /graphql?query=...` | Lỗi `405 Method Not Allowed` | `405 Method Not Allowed` | Máy chủ chỉ đăng ký `app.MapPost("/graphql", ...)` nên phương thức `GET` bị từ chối. |
| **8** | Thân JSON sai tên khóa `{"q": "{ assignments { id } }"}` | Lỗi `400` báo truy vấn rỗng | `400`: `"Truy van GraphQL khong duoc rong."` | Không có khóa `"query"` nên `request.Query` bị bind thành `null`, bị chặn ngay ở nấc 1 của `Execute`. |

---

## 6. Lược đồ tham khảo Bảng điều khiển giảng viên (BT4 – Slide 61 & 63)

```graphql
type Assignment {
  id: ID!
  title: String!
  dueDate: String!
  submissionCount: Int!
  gradedRate: Float!         # Tỉ lệ đã chấm (0..1)
  lateStudents: [Student!]!  # Danh sách sinh viên trễ hạn
}

type Student {
  code: String!
  fullName: String!
}

type Query {
  dashboard(courseId: ID!): [Assignment!]!
}
```

---

## 7. Hướng dẫn chạy kiểm tra

```powershell
# Di chuyển vào thư mục GraphqlSubmissionSystem
cd "Bai4/GraphqlSubmissionSystem"

# Terminal 1: Khởi động máy chủ API ở cổng 5000
dotnet run --project src/Submission.GraphqlApi --urls http://localhost:5000

# Terminal 2: Chạy máy khách Console (3 truy vấn + đo byte REST/GraphQL)
dotnet run --project src/Submission.GraphqlClient -- http://localhost:5000
```
