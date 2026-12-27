# Bài 4: EduSubmit GraphQL (`GraphqlSubmissionSystem`)

## 1. Thiết kế (5 câu hỏi thiết kế GraphQL)
1. **Màn hình cần trường nào?**
   - Màn hình danh sách bài tập cho sinh viên: `id`, `title`, `isOpen`.
   - Bảng điều khiển giảng viên: `id`, `title`, `dueDate`, `maxPoints`, `submissionCount`.
2. **Kiểu và quan hệ là gì?**
   - Kiểu `Assignment` gồm: `id: ID!`, `title: String!`, `description: String`, `dueDate: String!`, `isOpen: Boolean!`, `maxPoints: Int!`, `submissionCount: Int!`. Một `Assignment` có danh sách nhiều `Submission` (`studentCode`, `status`).
3. **Điểm vào ở đâu?**
   - `Query.assignments` thông qua điểm cuối duy nhất `POST /graphql`.
4. **Resolver lấy dữ liệu từ đâu?**
   - Các trường `id`, `title`, `description`, `isOpen`, `maxPoints` đọc trực tiếp từ thuộc tính của `Assignment`.
   - `dueDate` định dạng từ `DateOnly` sang chuỗi `yyyy-MM-dd`.
   - `submissionCount` là trường tính toán động từ `Submissions.Count`.
5. **Lỗi và giới hạn xử lý thế nào?**
   - Truy vấn rỗng, sai cú pháp `assignments { ... }`, hoặc chứa trường ngoài danh sách hỗ trợ đều bị chặn trước khi thực thi và trả về HTTP `400 Bad Request` kèm mảng `errors`. Truy vấn hợp lệ trả về HTTP `200 OK` kèm đối tượng `data`.

## 2. Giải thích kỹ thuật
- **Vì sao dùng `Dictionary<string, object?>` ở máy chủ (`ShapeAssignment`)?**
  - Hình dạng JSON trả về của GraphQL thay đổi linh hoạt theo từng truy vấn của máy khách (không dùng DTO cố định như REST). `Dictionary<string, object?>` cho phép chỉ thêm đúng các khóa được hỏi; các trường không được yêu cầu sẽ không xuất hiện trong JSON thay vì bị tuần tự hóa thành `null`.
- **Vì sao dùng `JsonElement?` ở máy khách (`GraphqlResponse`)?**
  - Vì mỗi truy vấn trả về một cấu trúc JSON khác nhau, máy khách không thể dùng một `record` C# cố định để ánh xạ. `JsonElement?` cho phép đọc động cây JSON theo đúng các trường đã yêu cầu.
- **Chọn REST hay GraphQL cho EduSubmit?**
  - Nên **kết hợp cả hai**: Giữ **REST** cho các thao tác nghiệp vụ cốt lõi có ranh giới rõ ràng và cần tận dụng bộ nhớ đệm HTTP (tạo bài tập, nộp bài, tải tệp); dùng **GraphQL** cho các màn hình tổng hợp nhiều dữ liệu (như bảng điều khiển giảng viên hoặc ứng dụng di động sinh viên) để tránh *over-fetching* và *under-fetching*.

## 3. Bảng kết quả phá thử (Thí nghiệm)

| Thao tác | Dự đoán | Kết quả thật | Giải thích |
| :--- | :--- | :--- | :--- |
| `{ assignments { Title } }` | Lỗi 400 báo không tìm thấy trường | `400 Bad Request`: `"Truong khong ho tro: Title..."` | Kiểm tra danh sách trường phân biệt chữ hoa/thường (`StringComparer.Ordinal`). |
| `{ assignment(id: 1) { title } }` | Lỗi 400 do sai cú pháp | `400 Bad Request`: `"Truy van can co dang..."` | Bản thực thi tối giản chưa hỗ trợ `argument` và trường gốc số ít `assignment`. |
| `{ assignments { id id title } }` | Trả về 200, trường `id` không bị lặp | `200 OK`, mỗi phần tử chỉ có 1 khóa `id` và `title` | Hàm `ParseAssignmentFields` dùng `.Distinct()` để loại bỏ trường trùng lặp. |
| Gửi `POST /graphql` thiếu header `Content-Type` | Lỗi 415 từ chối định dạng | `415 Unsupported Media Type` | Minimal API yêu cầu `Content-Type: application/json` để thực hiện model binding vào `GraphqlRequest`. |
| Gửi `GET /graphql?query=...` | Lỗi 405 sai phương thức | `405 Method Not Allowed` (`Allow: POST`) | Máy chủ chỉ ánh xạ duy nhất `app.MapPost("/graphql", ...)`. |
| Tắt máy chủ rồi chạy `Submission.GraphqlClient` | Lỗi kết nối mạng | `Loi ket noi may chu (http://localhost:5000): No connection could be made...` | Hai tiến trình độc lập; Client bắt `HttpRequestException` nên không bị sập. |

![Kết quả phá thử EduSubmit GraphQL](images/05-pha-thu.png)

## 4. Hướng dẫn chạy & Kết quả thực tế

### 4.1. Biên dịch solution (`dotnet build`)
```powershell
dotnet build GraphqlSubmissionSystem.slnx
```
Kết quả: `Build succeeded. 0 Warning(s), 0 Error(s)`.

![Build GraphqlSubmissionSystem solution](images/01-build-solution.png)

### 4.2. Khởi động máy chủ API & kiểm tra `GET /`, `GET /api/assignments`
- **Terminal 1 (Máy chủ):**
  ```powershell
  dotnet run --project src/Submission.GraphqlApi --urls http://localhost:5000
  ```
- **Kiểm tra `GET /` và điểm cuối REST `GET /api/assignments`:**
  - `GET /` trả về `200 OK` với thông tin dịch vụ (`SubmissionGraphqlApi`, `/graphql`, `/api/assignments`).
  - `GET /api/assignments` trả về `200 OK` đầy đủ mọi trường kèm danh sách `submissions` (622 byte).

![Khởi động API, GET / và GET /api/assignments](images/02-api-get-root-rest.png)

### 4.3. Kiểm thử các ca `POST /graphql` qua `requests.http` (Ca 2–5)
- **Ca 2 (Màn hình sinh viên):** `{ assignments { id title isOpen } }` → `200 OK`, chỉ trả 3 trường được chọn.
- **Ca 3 (Bảng điều khiển giảng viên + BT1 `maxPoints`):** `{ assignments { id title dueDate maxPoints submissionCount } }` → `200 OK`, trả đủ 5 trường gồm trường tính toán `submissionCount`.
- **Ca 4 (Trường không hỗ trợ):** `{ assignments { id score } }` → `400 Bad Request` kèm danh sách trường hợp lệ.
- **Ca 5 (Truy vấn rỗng):** `{ "query": "" }` → `400 Bad Request` (`"Truy van GraphQL khong duoc rong."`).

![Kiểm thử POST /graphql Ca 2-5](images/03-graphql-requests.png)

### 4.4. Chạy máy khách `Submission.GraphqlClient` & đo byte REST vs GraphQL
- **Terminal 2 (Máy khách):**
  ```powershell
  dotnet run --project src/Submission.GraphqlClient -- http://localhost:5000
  ```
- **Kết quả đo thực tế cho màn hình danh sách sinh viên:**
  - `REST GET /api/assignments`: **622 byte** (đủ mọi trường + `submissions`).
  - `GraphQL POST /graphql`: **189 byte** (`id`, `title`, `isOpen`).
  - GraphQL nhẹ hơn REST **69.6%** trên cùng tập dữ liệu mẫu.

![Chạy Submission.GraphqlClient và so sánh byte](images/04-client-and-byte-compare.png)