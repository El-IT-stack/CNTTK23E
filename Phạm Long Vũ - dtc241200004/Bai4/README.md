# Bài 4: Các kiểu API phía máy khách — REST và GraphQL

Sinh viên: **Phạm Long Vũ** — MSSV: `dtc241200004`

---

## 1. Trả lời 3 câu hỏi đầu giờ

1. **Cùng một danh sách bài tập, điện thoại cần 2 trường, trang giảng viên cần 5 trường. Một API có phục vụ được cả hai mà không thừa, không thiếu?**
   - **Được**, nếu sử dụng **GraphQL**. Máy chủ mở một điểm cuối duy nhất `POST /graphql` và công bố lược đồ; mỗi máy khách tự mô tả danh sách trường mình cần trong văn bản truy vấn và nhận lại JSON khớp đúng hình dạng đó (không *over-fetching*, không phải tách thêm URL riêng).

2. **Màn hình chi tiết lượt nộp cần dữ liệu từ 4 tài nguyên. Phải gọi máy chủ mấy lần?**
   - **REST thuần:** cần **4 lượt đi–về** (`/api/assignments/{id}`, `/api/users/{code}`, `/api/submissions/{id}`, `/api/submissions/{id}/result`), nếu mỗi lượt tốn 100 ms thì gọi tuần tự mất xấp xỉ 400 ms (hạn chế *under-fetching*).
   - **GraphQL:** chỉ cần **1 lượt đi–về** bằng một truy vấn lồng các quan hệ, máy chủ tự ghép dữ liệu qua các resolver con rồi trả về một lần.

3. **Đã có REST rồi, khi nào mới đáng thêm GraphQL? Có nên bỏ REST không?**
   - Chỉ đáng thêm GraphQL khi có **nhiều màn hình hoặc nhiều loại máy khách (web, iOS, Android)** mà mỗi màn hình cần một tổ hợp dữ liệu khác nhau, nhiều quan hệ lồng nhau hoặc băng thông di động hạn chế.
   - **Không bỏ REST:** giữ REST cho các thao tác cốt lõi có hợp đồng cố định, đơn giản, tải tệp nhị phân hoặc cần tận dụng bộ nhớ đệm HTTP/CDN. Hai cơ chế cùng tồn tại trong một hệ thống.

---

## 2. Phần 2: `BookGraphql` (Bước 1–8)

### 2.1. Lệnh chạy
- **Terminal 1 — Máy chủ (`BookGraphql.Api`, cổng `5200`):**
  ```powershell
  dotnet run --project "Phạm Long Vũ - dtc241200004/Bai4/BookGraphql/src/BookGraphql.Api" --urls http://localhost:5200
  ```
- **Terminal 2 — Máy khách (`BookGraphql.Client`):**
  ```powershell
  dotnet run --project "Phạm Long Vũ - dtc241200004/Bai4/BookGraphql/src/BookGraphql.Client" -- http://localhost:5200
  ```

### 2.2. Kết quả chạy thật (`BookGraphql.Client`)
```text
Truy van rut gon - chi can id va title
--------------------------------------
{
  "books": [
    { "id": 1, "title": "C# in Depth" },
    { "id": 2, "title": "Designing Data-Intensive Applications" },
    { "id": 3, "title": "Clean Architecture" },
    { "id": 4, "title": "ASP.NET Core in Action" },
    { "id": 5, "title": "Building Microservices" }
  ]
}

Truy van day du - tat ca cac truong
-----------------------------------
{
  "books": [
    { "id": 1, "title": "C# in Depth", "author": "Jon Skeet", "year": 2019, "genre": "Programming" },
    { "id": 2, "title": "Designing Data-Intensive Applications", "author": "Martin Kleppmann", "year": 2017, "genre": "Architecture" },
    { "id": 3, "title": "Clean Architecture", "author": "Robert C. Martin", "year": 2017, "genre": "Architecture" },
    { "id": 4, "title": "ASP.NET Core in Action", "author": "Andrew Lock", "year": 2023, "genre": "Web" },
    { "id": 5, "title": "Building Microservices", "author": "Sam Newman", "year": 2021, "genre": "Distributed Systems" }
  ]
}

Truy van loi - yeu cau truong khong ho tro
------------------------------------------
Loi 400: Truong khong ho tro: price. Cac truong ho tro: id, title, author, year, genre
```

### 2.3. Kiểm thử `BookGraphql/requests.http` (8 ca)
Tệp `BookGraphql/requests.http` gồm 8 ca kiểm thử: `GET /` (`200`), truy vấn rút gọn (`200`), truy vấn đầy đủ (`200`), trường lạ `price` (`400`), truy vấn rỗng (`400`), sai hoa thường `Title` (`400`), thiếu `Content-Type` (`415`), gọi `GET /graphql` (`405`).

### 2.4. Bảng Phá thử `BookGraphql` (6 dòng đã chạy thật)

| STT | Thao tác | Dự đoán của em | Kết quả thật (đã chạy) | Giải thích |
| :-: | :--- | :--- | :--- | :--- |
| 1 | Truy vấn `{ books { Title } }` | Báo lỗi `400` vì viết hoa chữ `T` | `400 Bad Request` — `"Truong khong ho tro: Title. Cac truong ho tro: id, title, author, year, genre"` | Lược đồ đối chiếu tên trường phân biệt hoa thường (`StringComparer.Ordinal`); tên trường GraphQL dùng `camelCase` |
| 2 | Truy vấn `{ book(id: 3) { title } }` | Lỗi `400` không khớp mẫu `books { ... }` | `400 Bad Request` — `"Truy van can co dang: query { books { id title } }."` | Bản tối giản chỉ có trường gốc `books` và chưa hỗ trợ tham số (argument) |
| 3 | Thân `{ "query": "" }` | Lỗi `400` truy vấn không được rỗng | `400 Bad Request` — `"Truy van GraphQL khong duoc rong."` | Bị chặn ngay tại nấc kiểm tra thứ 1 (`string.IsNullOrWhiteSpace`) của `ExecuteQuery` |
| 4 | Gọi `GET /graphql` | Lỗi `405` sai phương thức HTTP | `405 Method Not Allowed` | Điểm cuối `/graphql` chỉ được ánh xạ bằng `app.MapPost("/graphql", ...)` |
| 5 | `POST /graphql` bỏ header `Content-Type` | Lỗi `415` không đọc được JSON | `415 Unsupported Media Type` | Model binding của ASP.NET Core Minimal API yêu cầu `Content-Type: application/json` |
| 6 | Tắt máy chủ `BookGraphql.Api` rồi chạy `BookGraphql.Client` | Máy khách báo lỗi kết nối mạng, không bị sập | Bắt được `HttpRequestException`: `No connection could be made because the target machine actively refused it. (localhost:5200)` | Máy chủ và máy khách là hai tiến trình độc lập giao tiếp qua HTTP |

---

## 3. Phần 3: EduSubmit GraphQL (`GraphqlSubmissionSystem`)

### 3.1. Thiết kế (Trả lời 5 câu hỏi thiết kế cho EduSubmit)

1. **Màn hình cần trường nào?**
   - Danh sách bài tập cho sinh viên: `id`, `title`, `isOpen` (và `maxPoints` ở BT1).
   - Bảng điều khiển cho giảng viên: `id`, `title`, `dueDate`, `submissionCount`.
2. **Kiểu và quan hệ là gì?**
   - Kiểu `Assignment { id, title, description, dueDate, isOpen, maxPoints, submissionCount }`; một `Assignment` chứa danh sách nhiều `Submission` (`studentCode`, `status`).
3. **Điểm vào ở đâu?**
   - Trường gốc `Query.assignments` thông qua điểm cuối duy nhất `POST /graphql`. (Điểm cuối `GET /api/assignments` kiểu REST được giữ bên cạnh để đối chiếu kích thước phản hồi).
4. **Resolver lấy dữ liệu từ đâu?**
   - 5 trường `id`, `title`, `description`, `isOpen`, `maxPoints` đọc thẳng thuộc tính của `Assignment` trong bộ nhớ; `dueDate` định dạng từ `DateOnly` sang chuỗi `yyyy-MM-dd`; `submissionCount` là **trường tính ra** bằng `assignment.Submissions.Count` để máy khách không phải tải toàn bộ mảng bài nộp về tự đếm.
5. **Lỗi và giới hạn?**
   - Truy vấn rỗng, sai dạng `assignments { ... }`, hoặc chứa trường không nằm trong `SupportedAssignmentFields` $\rightarrow$ trả `400 Bad Request` kèm mảng `errors` (`data = null`, thuộc tính `HasErrors` gắn `[JsonIgnore]` để giữ đúng chuẩn JSON GraphQL). Hợp lệ $\rightarrow$ trả `200 OK` kèm `data`.

### 3.2. Giải thích kỹ thuật

- **Vì sao dùng `Dictionary<string, object?>` ở máy chủ và `JsonElement` ở máy khách?**
  - **Ở máy chủ (`Dictionary<string, object?>`):** Nếu trả về trực tiếp đối tượng `Assignment` hoặc một DTO cố định, bộ tuần tự hóa JSON sẽ xuất ra tất cả các thuộc tính của lớp (kể cả trường máy khách không hỏi). Khi dùng `Dictionary<string, object?>` trong `ShapeAssignment`, chỉ những trường nằm trong `requestedFields` mới được thêm làm khóa của từ điển — trường không được hỏi sẽ **không xuất hiện khóa trong JSON**.
  - **Ở máy khách (`JsonElement`):** Cùng một điểm cuối `/graphql` nhưng mỗi màn hình gửi một truy vấn khác nhau nên nhận về cấu trúc JSON khác nhau. Không một DTO cố định nào khớp chung cho mọi câu hỏi (nếu tạo DTO chung thì các trường không hỏi sẽ mang giá trị mặc định dễ gây nhầm lẫn). `JsonElement` cho phép giữ cây JSON linh hoạt theo đúng các trường đã hỏi sau khi đã kiểm tra mã trạng thái HTTP và mảng `Errors`.

- **Chọn REST hay GraphQL cho EduSubmit?**
  - **EduSubmit giữ cả hai cơ chế cho đúng vai trò của từng màn hình:**
    - **REST** phục vụ các thao tác cốt lõi có hợp đồng rõ ràng, dữ liệu đầu vào/ra cố định và tận dụng tốt mã trạng thái / bộ nhớ đệm HTTP: tạo bài tập, nộp bài (`POST /api/assignments/{id}/submissions` $\rightarrow$ `201 Created`), đọc trạng thái một lượt nộp (`GET /api/submissions/{id}`), tải tệp nén bài nộp.
    - **GraphQL** phục vụ **bảng điều khiển giảng viên** và **màn hình danh sách gọn trên thiết bị di động**: nơi mỗi màn hình cần tổ hợp trường khác nhau và trường tổng hợp (`submissionCount`), giúp triệt tiêu *over-fetching* (nhẹ hơn ~70% dung lượng byte), giảm số lượt đi–về (*under-fetching*) và tránh phình điểm cuối REST khi giao diện mở rộng.

### 3.3. Lệnh chạy và Kết quả chạy thật (`GraphqlSubmissionSystem`)

- **Terminal 1 — Máy chủ (`Submission.GraphqlApi`, cổng `5000`):**
  ```powershell
  dotnet run --project "Phạm Long Vũ - dtc241200004/Bai4/GraphqlSubmissionSystem/src/Submission.GraphqlApi" --urls http://localhost:5000
  ```
- **Terminal 2 — Máy khách (`Submission.GraphqlClient`):**
  ```powershell
  dotnet run --project "Phạm Long Vũ - dtc241200004/Bai4/GraphqlSubmissionSystem/src/Submission.GraphqlClient" -- http://localhost:5000
  ```

- **Kết quả chạy thật trên máy khách:**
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

  BT1 - Truy van kem truong maxPoints
  -----------------------------------
  {
    "assignments": [
      { "id": 1, "title": "Bai tap REST API", "maxPoints": 10 },
      { "id": 2, "title": "Bai tap SignalR", "maxPoints": 10 },
      { "id": 3, "title": "Bai tap GraphQL", "maxPoints": 10 }
    ]
  }

  Truy van loi - truong khong ho tro
  ----------------------------------
  Loi 400: Truong khong ho tro: score. Cac truong ho tro: id, title, description, dueDate, isOpen, maxPoints, submissionCount.

  So sanh kich thuoc phan hoi cho man hinh danh sach
  REST    GET  /api/assignments : 634 byte (du moi truong)
  GraphQL POST /graphql         : 189 byte (id, title, isOpen) -> nhe hon 70.2%

  BT3 - Do hieu nang 10 lan goi (id, title)
  REST    10 lan : 6340 byte | 4.5 ms
  GraphQL 10 lan : 1460 byte | 5.8 ms
  ```
![alt text](anh/anh1.png)
### 3.4. Kiểm thử `GraphqlSubmissionSystem/requests.http` (14 ca)
Tệp `GraphqlSubmissionSystem/requests.http` lưu đầy đủ **14 ca kiểm thử** ($\ge 7$ ca theo yêu cầu):
1. `GET /` $\rightarrow$ `200 OK`
2. `GET /api/assignments` (REST đối chứng) $\rightarrow$ `200 OK`
3. Truy vấn gọn cho sinh viên (`id title isOpen`) $\rightarrow$ `200 OK`
4. Truy vấn bảng điều khiển giảng viên (`id title dueDate submissionCount`) $\rightarrow$ `200 OK`
5. Truy vấn BT1 có `maxPoints` (`id title maxPoints`) $\rightarrow$ `200 OK`
6. Trường lạ `score` $\rightarrow$ `400 Bad Request`
7. Truy vấn rỗng `""` $\rightarrow$ `400 Bad Request`
8. Sai hoa thường `Title` $\rightarrow$ `400 Bad Request`
9. Truy vấn lồng `submissions { status }` $\rightarrow$ `400 Bad Request`
10. Truy vấn có argument `assignment(id: 1)` $\rightarrow$ `400 Bad Request`
11. Trường trùng `{ assignments { id id title } }` $\rightarrow$ `200 OK` (`id` chỉ xuất hiện 1 lần)
12. Thiếu header `Content-Type` $\rightarrow$ `415 Unsupported Media Type`
13. Gọi `GET /graphql?query=...` $\rightarrow$ `405 Method Not Allowed`
14. Sai tên khóa JSON `{"q": "..."}` $\rightarrow$ `400 Bad Request`
![alt text](anh/thunghiem1.png) 
![alt text](anh/thunghiem2.png)
### 3.5. Bảng Phá thử `EduSubmit GraphQL` (Đủ 8 ca đã chạy thật)

| STT | Thao tác (`requests.http`) | Dự đoán trước khi chạy | Kết quả chạy thật | Giải thích |
| :-: | :--- | :--- | :--- | :--- |
| 1 | `{ assignments { Title } }` | Lỗi `400` không hỗ trợ trường `Title` | `400 Bad Request` — `{"data":null,"errors":["Truong khong ho tro: Title..."]}` | `SupportedAssignmentFields` kiểm tra bằng `StringComparer.Ordinal` phân biệt chữ hoa – chữ thường |
| 2 | `{ assignments { title submissions { status } } }` | Lỗi `400` sai mẫu truy vấn | `400 Bad Request` — `{"data":null,"errors":["Truy van can co dang: query { assignments { id title } }."]}` | Biểu thức chính quy `[A-Za-z\s]+?` của bản học tập chỉ đọc danh sách trường phẳng, chưa hỗ trợ cặp `{ }` lồng nhau |
| 3 | `{ assignment(id: 1) { title } }` | Lỗi `400` sai mẫu truy vấn | `400 Bad Request` — `{"data":null,"errors":["Truy van can co dang: query { assignments { id title } }."]}` | Bản học tập chỉ khớp trường gốc `assignments` không tham số, chưa hỗ trợ argument `(id: 1)` |
| 4 | `{ assignments { id id title } }` | Trả `200`, khóa `id` không bị lặp lại | `200 OK` — mỗi bài tập chỉ xuất hiện đúng 1 khóa `"id"` và `"title"` | `ParseAssignmentFields` gọi `.Distinct(StringComparer.Ordinal)` loại bỏ tên trường bị trùng |
| 5 | `query { banana { id } assignments { id } }` | Trả `200`, bỏ qua `banana` | `200 OK` — `{"data":{"assignments":[{"id":1},{"id":2},{"id":3}]},"errors":null}` | Regex chỉ tìm mảnh `assignments { ... }` mà không phân tích toàn bộ cây cú pháp: minh họa lý do dự án thực tế cần dùng thư viện chuẩn như Hot Chocolate |
| 6 | `POST /graphql` thiếu header `Content-Type` | Lỗi `415` không nhận diện kiểu nội dung | `415 Unsupported Media Type` | Model binding của ASP.NET Core đòi hỏi `Content-Type: application/json` để giải mã `GraphqlRequest` |
| 7 | `GET /graphql?query={assignments{id}}` | Lỗi `405` không cho phép `GET` | `405 Method Not Allowed` | Máy chủ chỉ đăng ký tuyến bằng `app.MapPost("/graphql", ...)` |
| 8 | Thân JSON `{"q": "{ assignments { id } }"}` | Lỗi `400` truy vấn rỗng | `400 Bad Request` — `{"data":null,"errors":["Truy van GraphQL khong duoc rong."]}` | Khóa `"q"` không khớp thuộc tính `Query` của `GraphqlRequest` $\rightarrow$ `request.Query` nhận `null` và dừng ngay ở nấc 1 |

---

## 4. Bài tập cuối chương (BT1, BT3, BT4)

### 4.1. BT1 — Thêm trường `maxPoints` (Đã cài đặt trong mã nguồn)
- Đã bổ sung `int MaxPoints` vào `record Assignment`, gán `MaxPoints: 10` cho 3 bài tập mẫu, thêm `"maxPoints"` vào `SupportedAssignmentFields`, thêm nhánh `"maxPoints" => assignment.MaxPoints` trong `ShapeAssignment` và kiểm thử thành công trên cả `Submission.GraphqlClient` lẫn `requests.http`.

### 4.2. BT3 — Đo hiệu năng 10 lần gọi (`id`, `title`)

| Cơ chế (10 lần gọi liên tiếp) | Tổng dung lượng phản hồi | Tổng thời gian (`localhost`) |
| :--- | :---: | :---: |
| **REST** (`GET /api/assignments`) | `6 340 byte` | `4,5 ms` |
| **GraphQL** (`POST /graphql` lấy `id`, `title`) | `1 460 byte` | `5,8 ms` |

- **Nhận xét:** GraphQL nhỏ hơn **~4,3 lần** về dung lượng byte vì không gửi thừa `description`, `dueDate`, `isOpen`, `maxPoints` và mảng `submissions`. Trên cùng máy (`localhost` không có độ trễ mạng), thời gian gần tương đương nhau và GraphQL nhỉnh hơn ~1,3 ms do máy chủ phải chạy Regex phân tích và đối chiếu lược đồ. Trên mạng di động chậm hoặc khi danh sách `submissions` lớn, lợi thế giảm byte của GraphQL sẽ giúp tổng thời gian truyền tải nhanh hơn rõ rệt.

### 4.3. BT4 — Thiết kế lược đồ SDL cho bảng điều khiển giảng viên

```graphql
type Assignment {
  id: ID!
  title: String!
  dueDate: String!
  maxPoints: Int!
  submissionCount: Int!
  gradedRate: Float!          # Tỉ lệ bài đã chấm (0.0 .. 1.0)
  lateStudents: [Student!]!   # Danh sách sinh viên nộp trễ hạn
}

type Student {
  code: String!
  fullName: String!
}

type Query {
  dashboard(courseId: ID!): [Assignment!]!
}

# Truy vấn một lượt duy nhất cho toàn bộ màn hình bảng điều khiển:
# query {
#   dashboard(courseId: "PTUDPT") {
#     title
#     submissionCount
#     gradedRate
#     lateStudents { code fullName }
#   }
# }
```
