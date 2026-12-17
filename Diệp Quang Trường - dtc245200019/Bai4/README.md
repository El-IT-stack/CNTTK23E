# Bài 4: Các kiểu API phía máy khách — REST và GraphQL

**Sinh viên:** Diệp Quang Trường — **MSSV:** `dtc245200019`  
**Cấu trúc thư mục `Bai 4/`:**
- `BookGraphql/`: Giải pháp luyện tập Phần 2 (cài đặt 5 bước máy chủ GraphQL tối giản + máy khách `HttpClient` / `JsonElement`, cổng `5200`).
- `GraphqlSubmissionSystem/`: Giải pháp thực hành Phần 3 — **EduSubmit GraphQL** (cổng `5000`, gồm giải pháp chính trong `src/` có BT1 `maxPoints` và phần bài tập mở rộng BT2–BT4 trong `LoiGiai/`).

---

## Phần 1: Thực hành `BookGraphql` (Slide 31–49)

### 1.1. Lệnh chạy hai tiến trình & ảnh minh chứng Bước 1–3
```powershell
# Terminal 1 - Máy chủ (cổng 5200)
dotnet run --project BookGraphql/src/BookGraphql.Api --urls http://localhost:5200

# Terminal 2 - Máy khách console
dotnet run --project BookGraphql/src/BookGraphql.Client -- http://localhost:5200
```

![Bước 1 - Build BookGraphql](anh/book-b1-build.png)
![Bước 3 - Điểm cuối GET /](anh/book-b3-endpoint.png)
![Bước 5-6 - Kiểm tra 4 nấc và ShapeBook](anh/book-b5-6-curl.png)

### 1.2. Kết quả chạy thật máy khách `BookGraphql.Client` (Bước 7 — 3 truy vấn)
![Bước 7 - BookGraphql Client](anh/book-b7-client.png)
```text
Truy van rut gon - chi can id va title
--------------------------------------
{
  "books": [
    { "id": 1, "title": "C# in Depth" },
    { "id": 2, "title": "Designing Data-Intensive Applications" },
    { "id": 3, "title": "Clean Architecture" },
    { "id": 4, "title": "ASP.NET Core in Action" },
    { "id": 5, "title": "Distributed Systems" }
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
    { "id": 5, "title": "Distributed Systems", "author": "Maarten van Steen", "year": 2023, "genre": "Distributed" }
  ]
}

Truy van loi - yeu cau truong khong ho tro
------------------------------------------
Loi 400: Truong khong ho tro: price. Cac truong ho tro: id, title, author, year, genre.
```

### 1.3. Bảng phá thử `BookGraphql` (Bước 8 — Slide 41)

![Bước 8 - Phá thử BookGraphql](anh/book-b8-phathu.png)

| Thao tác | Dự đoán | Kết quả thật (đã chạy) | Giải thích |
|---|---|---|---|
| Truy vấn `{ books { Title } }` | Lỗi 400 do viết hoa `Title` | `400`: `{"data":null,"errors":["Truong khong ho tro: Title. ..."]}` | Kiểm tra trường dùng `StringComparer.Ordinal` nên phân biệt hoa thường. |
| Truy vấn `{ book(id: 3) { title } }` | Lỗi 400 do chưa hỗ trợ argument | `400`: `{"data":null,"errors":["Truy van can co dang: query { books { id title } }."]}` | Bộ phân tích Regex tối giản chỉ khớp mẫu `books { ... }`. |
| Thân `{ "query": "" }` | Lỗi 400 truy vấn rỗng | `400`: `{"data":null,"errors":["Truy van GraphQL khong duoc rong."]}` | Bị chặn ở nấc 1 trong `ExecuteQuery`. |
| Gửi `GET /graphql` | Lỗi 405 sai phương thức | `405 Method Not Allowed` | Máy chủ chỉ ánh xạ `app.MapPost("/graphql", ...)`. |
| Bỏ header `Content-Type` | Lỗi 415 định dạng | `415 Unsupported Media Type` | Model binding record `GraphqlRequest` yêu cầu `application/json`. |
| Tắt máy chủ rồi chạy máy khách | Không kết nối được tới cổng `5200` | `Loi ket noi: No connection could be made because the target machine actively refused it. (localhost:5200)` | Hai tiến trình độc lập; máy khách bắt `HttpRequestException` nên không sập. |

---

## Phần 2: `EduSubmit GraphQL` (`GraphqlSubmissionSystem`)

### 2.1. Thiết kế — Trả lời 5 câu hỏi thiết kế (Slide 52)

1. **① Màn hình cần trường nào?**
   - Màn hình danh sách gọn cho sinh viên: `id`, `title`, `isOpen` *(kèm ca BT1 kiểm tra `maxPoints`)*.
   - Màn hình bảng điều khiển giảng viên: `id`, `title`, `dueDate`, `submissionCount`.
2. **② Kiểu và quan hệ là gì?**
   - `Assignment { id: ID!, title: String!, description: String!, dueDate: String!, isOpen: Boolean!, maxPoints: Int!, submissionCount: Int!, submissions: [Submission!]! }`.
   - Quan hệ `1-N`: một `Assignment` chứa danh sách nhiều `Submission(studentCode, status)`.
3. **③ Điểm vào ở đâu?**
   - Điểm vào đọc: `Query.assignments` (trong `LoiGiai` mở rộng thêm `assignment(id: ID!)` và `Mutation.submitAssignment`).
   - Điểm cuối HTTP duy nhất: `POST /graphql` (cổng `5000`), kèm `GET /api/assignments` kiểu REST để đo so sánh kích thước phản hồi.
4. **④ Resolver lấy dữ liệu từ đâu?**
   - Các trường đọc thẳng (`id`, `title`, `description`, `isOpen`, `maxPoints`) lấy từ thuộc tính có sẵn của `record Assignment`.
   - `dueDate` định dạng `DateOnly.ToString("yyyy-MM-dd")` cho khớp kiểu `String!` của lược đồ.
   - `submissionCount` là trường tính toán: `assignment.Submissions.Count`.
5. **⑤ Lỗi và giới hạn?**
   - Nấc 1: truy vấn rỗng/null → `400` `"Truy van GraphQL khong duoc rong."`
   - Nấc 2: không khớp cú pháp `assignments { ... }` → `400` `"Truy van can co dang: ..."`
   - Nấc 3: có trường không nằm trong `SupportedAssignmentFields` → `400` `"Truong khong ho tro: ..."`
   - Hợp lệ → `200 OK` kèm `{ "data": { "assignments": [...] }, "errors": null }`.

### 2.2. Giải thích kỹ thuật (Tiêu chí 3 — 2 điểm)

- **Vì sao máy chủ dùng `Dictionary<string, object?>` (`ShapeAssignment`)?**
  - Nếu trả trực tiếp `record Assignment`, trình tuần tự hóa JSON luôn xuất đầy đủ cả 7 thuộc tính → quay lại lỗi *over-fetching*.
  - `Dictionary<string, object?>` chỉ thêm đúng những khóa nằm trong `requestedFields` nên JSON đầu ra chỉ có các khóa máy khách hỏi (khóa không hỏi sẽ không xuất hiện, không bị `null`).
- **Vì sao máy khách dùng `JsonElement? Data`?**
  - Cùng một URL `POST /graphql`, mỗi truy vấn trả về một hình dạng JSON khác nhau (màn hình SV có 3 khóa, màn hình GV có 4 khóa, truy vấn BT1 có `maxPoints`). Nếu dùng DTO cố định như REST sẽ không khớp linh hoạt; `JsonElement` cho phép đọc cấu trúc JSON động ngay khi chạy mà không cần khai báo nhiều DTO.
- **Chiến lược kết hợp REST và GraphQL cho EduSubmit:**
  - **Giữ REST** cho các thao tác cốt lõi, tài nguyên cố định hoặc cần HTTP cache / multipart upload: tạo bài tập (`POST /api/assignments`), nộp bài (`POST /api/.../submissions`), đọc trạng thái lượt nộp (`GET /api/submissions/{id}` cho SignalR đồng bộ lại).
  - **Dùng GraphQL** cho các màn hình cần tổ hợp linh hoạt hoặc hiển thị gọn trên nhiều thiết bị: danh sách bài tập rút gọn trên di động và bảng điều khiển tổng hợp giảng viên (`submissionCount`, `dueDate`, quan hệ lồng `submissions`).

### 2.3. Lệnh chạy và ảnh minh chứng từng bước (`GraphqlSubmissionSystem`)
```powershell
# Terminal 1 - Máy chủ EduSubmit GraphQL (cổng 5000)
dotnet run --project GraphqlSubmissionSystem/src/Submission.GraphqlApi --urls http://localhost:5000

# Terminal 2 - Máy khách kiểm thử 2 màn hình + BT1 + lỗi + đo byte
dotnet run --project GraphqlSubmissionSystem/src/Submission.GraphqlClient -- http://localhost:5000
```

![EduSubmit Bước 1-3 - Build và GET /](anh/edu-b1-build.png)
![EduSubmit Bước 4-5 - Hai hình dạng JSON, BT1 maxPoints và 400 trường lạ](anh/edu-b4-5-shape.png)
![EduSubmit Bước 6-7 - Máy khách và so sánh byte](anh/edu-b6-7-client.png)

**Kết quả chạy thật (đo ngày 02/12/2026):**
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

Truy van BT1 - lay id, title, maxPoints
---------------------------------------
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
-------------------------------------------------
REST    GET  /api/assignments : 648 byte (du moi truong)
GraphQL POST /graphql         : 189 byte (id, title, isOpen)
Tiet kiem bang thong         : 70,8%
```

### 2.4. Bảng phá thử EduSubmit GraphQL (Bước 8 — 8 ca chạy thật, Slide 60)

![EduSubmit Bước 8 - Phá thử 8 ca](anh/edu-b8-phathu.png)

| Thao tác (`requests.http`) | Dự đoán | Kết quả thật (đã chạy) | Giải thích |
|---|---|---|---|
| `{ assignments { Title } }` | Lỗi 400 trường lạ | `400`: `"Truong khong ho tro: Title. ..."` | Tên trường phân biệt hoa thường (`Ordinal`). |
| `{ assignments { title submissions { status } } }` | Lỗi 400 do chưa parse được lồng | `400`: `"Truy van can co dang: ..."` | Regex bản chính chỉ đọc 1 cặp `{ }`; bản lồng đã làm ở `LoiGiai` (BT2). |
| `{ assignment(id: 1) { title } }` | Lỗi 400 do chưa có argument | `400`: `"Truy van can co dang: ..."` | Bản chính chưa phân tích `assignment(id: 1)`. |
| `{ assignments { id id title } }` | Trả 200, không lặp khóa `id` | `200`: `{"id":1,"title":"Bai tap REST API"}` | `Distinct(StringComparer.Ordinal)` loại bỏ trường hỏi trùng. |
| `query { banana { id } assignments { id } }` | Regex chỉ bắt phần `assignments` | `200`: `{"assignments":[{"id":1},{"id":2},{"id":3}]}` | Hạn chế của Regex không đọc toàn cây cú pháp; minh họa lý do thực tế phải dùng thư viện chuẩn (Hot Chocolate). |
| `POST /graphql` thiếu `Content-Type` | Lỗi 415 | `415 Unsupported Media Type` | Minimal API bắt buộc `application/json` khi bind JSON body. |
| `GET /graphql?query=...` | Lỗi 405 | `405 Method Not Allowed` | Chỉ ánh xạ `POST /graphql`. |
| Thân `{"q": "{ assignments { id title } }"}` | Lỗi 400 truy vấn rỗng | `400`: `"Truy van GraphQL khong duoc rong."` | Sai tên khóa JSON (`q` thay vì `query`) nên `request.Query == null`. |

---

## Phần 2.5: Bài tập cuối chương (`LoiGiai/` — Điểm cộng, Slide 61–63)

![LoiGiai - BT2, Variable, Alias, Mutation và đo hiệu năng BT3](anh/edu-loigiai.png)

Chạy lời giải mở rộng:
```powershell
# Terminal 1
dotnet run --project GraphqlSubmissionSystem/LoiGiai/Submission.GraphqlApi --urls http://localhost:5000

# Terminal 2
dotnet run --project GraphqlSubmissionSystem/LoiGiai/Submission.GraphqlClient -- http://localhost:5000
```

- **BT1 (`maxPoints`):** Đã tích hợp sẵn cả trong bản chính (`src/`) và `LoiGiai/`.
- **BT2 (Bộ phân tích cú pháp đệ quy `GraphqlParser.cs` + `EduSchema.cs`):**
  - Hỗ trợ truy vấn lồng (`assignments(isOpen: true) { id title maxPoints submissions { studentCode status } }`), tham số `argument`, biến `variable` (`query ChiTiet($id: ID!)`), bí danh `alias` (`dangMo`, `daDong`), `mutation` (`submitAssignment`), và endpoint `GET /graphql/schema` in lược đồ SDL (`446 byte`).
  - Lỗi cú pháp thiếu `}` trả `400`: `"Loi cu phap: Truy van ket thuc dot ngot (thieu '}')."`
- **BT3 (Đo hiệu năng thật 10 lần gọi lấy `id, title`):**
  ```text
  REST    GET  /api/assignments (10 lan):   6920 byte | 2,43 ms
  GraphQL POST /graphql         (10 lan):   1460 byte | 5,83 ms
  Ty le nho hon (GraphQL vs REST)       : nho hon ~4,7 lan
  ```
  - **Nhận xét:** Kích thước payload GraphQL nhỏ hơn **~4,7 lần** vì lược bỏ `description`, `dueDate`, `submissions`; thời gian chạy trên cùng máy localhost gần tương đương (GraphQL nhỉnh hơn ~3,4 ms do chi phí phân tích cú pháp và phản xạ `Dictionary`), nhưng trên mạng di động độ trễ cao thì lượng byte nhỏ hơn giúp giảm thời gian tải rõ rệt.
- **BT4 (Lược đồ SDL bảng điều khiển giảng viên — không cần cài đặt):**
  ```graphql
  type Assignment {
    id: ID!
    title: String!
    dueDate: String!
    submissionCount: Int!
    gradedRate: Float!
    lateStudents: [Student!]!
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

## Phần 3: Trả lời 3 câu hỏi đầu giờ (Slide 66)

1. **Một API có phục vụ được cả màn hình 2 trường và 5 trường mà không thừa, không thiếu?**
   - **Được**, nếu máy khách tự mô tả đúng danh sách trường mình cần trong câu truy vấn GraphQL gửi tới `POST /graphql`. Thực tế đã chạy với cùng 1 endpoint `POST /graphql` trả về 2 hình dạng JSON hoàn toàn khác nhau cho màn hình sinh viên (`id, title, isOpen` — 189 byte) và bảng điều khiển giảng viên (`id, title, dueDate, submissionCount`).
2. **Màn hình chi tiết lượt nộp cần dữ liệu từ 4 tài nguyên. Phải gọi máy chủ mấy lần?**
   - Với **REST thuần**: cần **4 lượt đi–về** (`/api/assignments/{id}`, `/api/users/{code}`, `/api/submissions/{id}`, `/api/submissions/{id}/result`), tốn khoảng $4 \times 100\text{ ms} \approx 400\text{ ms}$ nếu gọi tuần tự.
   - Với **GraphQL**: chỉ cần **1 truy vấn lồng** duy nhất để máy chủ tự ghép các quan hệ và trả về trong 1 lượt đi–về ($\approx 100\text{ ms}$).
3. **Đã có REST rồi, khi nào mới đáng thêm GraphQL? Có nên bỏ REST không?**
   - **Đáng thêm GraphQL khi:** hệ thống có nhiều màn hình khác nhau (web, di động), mỗi màn hình cần một tổ hợp dữ liệu lồng nhau khác nhau, hoặc băng thông di động hạn chế.
   - **Không bỏ REST:** giữ REST cho các thao tác CRUD chuẩn, hợp đồng cố định, tải tệp nhị phân (`multipart`), và các API cần tận dụng bộ nhớ đệm HTTP (`ETag`, `Cache-Control`, CDN).

---

## Phần 4: Trả lời 7 câu hỏi ôn tập và thảo luận (Slide 67)

1. **Ví dụ *over-fetching* và *under-fetching* trong API quản lý bài tập:**
   - *Over-fetching:* Màn hình danh sách bài tập trên điện thoại chỉ cần `id`, `title`, `isOpen` (189 byte), nhưng `GET /api/assignments` trả cả `description`, `dueDate`, `maxPoints` và toàn bộ mảng `submissions` (648 byte → dư ~70,8%).
   - *Under-fetching:* Màn hình chi tiết lượt nộp cần tên bài tập, họ tên sinh viên, trạng thái nộp và điểm số — với REST phải gọi tới 4 endpoint khác nhau mới gom đủ dữ liệu.
2. **Vai trò lược đồ (*Schema*), truy vấn (*Query*), bộ phân giải (*Resolver*) trong một yêu cầu:**
   - **Lược đồ (SDL):** Hợp đồng chặt quy định kiểu dữ liệu, trường nào tồn tại và kiểu trả về; dùng để kiểm tra trước khi thực thi (`{ assignments { score } }` bị chặn ngay ở bước kiểm tra).
   - **Truy vấn (Query):** Văn bản do máy khách gửi lên chỉ định chính xác các trường và quan hệ cần lấy.
   - **Bộ phân giải (Resolver):** Các hàm phía máy chủ ánh xạ và lấy/tính giá trị cho từng trường được hỏi (`ShapeAssignment`, tính `submissionCount`).
3. **Giải thích `!` và `[Type!]!` trong SDL:**
   - Dấu `!` biểu thị **không được `null`** (non-nullable).
   - `[Type!]!` nghĩa là: danh sách trả về **không được `null`** (có thể là `[]` rỗng) **và từng phần tử bên trong danh sách cũng không được `null`**. Ví dụ: `submissions: [Submission!]!`. (Khác với `[String]!` là danh sách không `null` nhưng phần tử bên trong có thể `null`).
4. **Vấn đề `N + 1`: khi nào xảy ra và giải quyết bằng gì?**
   - *Khi nào xảy ra:* Khi truy vấn lồng (ví dụ lấy $N$ bài tập trong 1 câu SQL, sau đó resolver của trường `submissions` lại chạy $N$ câu SQL riêng lẻ cho từng bài tập → tổng cộng $N + 1$ lần gọi CSDL).
   - *Giải quyết:* Dùng **DataLoader** để gom các khóa cần tải trong một lượt thực thi thành 1 truy vấn lô (`WHERE AssignmentId IN (1, 2, 3, ...)`), giảm từ $N + 1$ lượt xuống còn 2 lượt.
5. **Truy vấn có trường không hỗ trợ thì API trả gì? Vì sao không trả hết để máy khách tự lọc?**
   - API dừng ở bước kiểm tra lược đồ và trả mã **`400 Bad Request`** kèm thông báo lỗi trong `errors` (`Truong khong ho tro: ...`), chưa chạm vào dữ liệu.
   - *Không trả hết để máy khách tự lọc vì:* sẽ làm lộ dữ liệu nhạy cảm không thuộc hợp đồng API, vẫn tốn băng thông truyền tải dư thừa qua mạng (*over-fetching*), và không phát hiện được lỗi gõ sai tên trường của lập trình viên máy khách.
6. **Ứng dụng di động 12 màn hình, mỗi màn hình 3–5 tài nguyên, băng thông hạn chế: chọn gì, vì sao?**
   - **Chọn GraphQL**, vì: (1) mỗi màn hình tự lấy đúng tổ hợp 3–5 tài nguyên lồng nhau trong **1 lượt đi–về** thay vì 3–5 request REST; (2) chỉ chọn trường màn hình cần dùng giúp tiết kiệm đáng kể dung lượng 4G/pin trên thiết bị di động; (3) dễ thay đổi giao diện di động mà không phải tạo thêm hàng loạt endpoint REST mới.
7. **3 chiến lược bảo vệ máy chủ GraphQL khỏi truy vấn quá sâu, quá nặng:**
   1. **Giới hạn độ sâu truy vấn (*Query Depth Limiting*):** Ví dụ chỉ cho phép lồng tối đa 3–4 cấp, chặn các truy vấn vòng lặp sâu vô hạn (`assignment -> submissions -> assignment -> ...`).
   2. **Tính và giới hạn độ phức tạp (*Query Complexity / Cost Analysis*):** Gán trọng số cho từng trường/danh sách; từ chối thực thi nếu tổng điểm vượt ngưỡng cho phép.
   3. **Giới hạn thời gian thực thi (*Timeout*) & Phân trang bắt buộc (*Pagination*):** Đặt timeout cho resolver và giới hạn kích thước trang (`first`/`limit`) để tránh tải hàng vạn bản ghi trong một truy vấn.
