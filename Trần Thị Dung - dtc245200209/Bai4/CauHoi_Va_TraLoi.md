# Tổng hợp đầy đủ câu hỏi & đáp án — Bài 4: Các kiểu API phía máy khách (REST và GraphQL)

Tài liệu này tổng hợp và trả lời đầy đủ toàn bộ câu hỏi trong bài giảng **Bài 4: REST và GraphQL** ([Bai4_REST-va-GraphQL.pdf](Bai4_REST-va-GraphQL.pdf)), bao gồm:
- 3 câu hỏi đầu giờ (Slide 3 & 66)
- Tất cả câu hỏi Thử thách / Kiểm tra / Nhiệm vụ / Luyện tập trong bài
- 4 Bài tập cuối chương (BT1–BT4, Slide 61–63)
- 7 Câu hỏi ôn tập và thảo luận cuối chương 4 (Slide 67)

---

## Phần A — Ba câu hỏi đầu giờ (Slide 3 & Slide 66)

### Câu 1: Cùng một danh sách bài tập, điện thoại cần 2 trường, trang giảng viên cần 5 trường. Một API có phục vụ được cả hai mà không thừa, không thiếu?
- **Trả lời:** **Có**, nếu dùng **GraphQL**. Máy khách tự mô tả danh sách trường cần lấy trong thân truy vấn gửi tới một điểm cuối duy nhất `POST /graphql`.
  - Điện thoại gửi `{ assignments { id title } }` → nhận đúng 2 trường.
  - Trang giảng viên gửi `{ assignments { id title dueDate isOpen submissionCount } }` → nhận đúng 5 trường.
  - Ngược lại, với REST thuần, cùng một URL `GET /api/assignments` sẽ trả DTO cố định nên điện thoại bị **truy xuất thừa (over-fetching)** hoặc máy chủ phải đẻ thêm URL riêng như `/api/assignments/summary` (**phình điểm cuối**).

### Câu 2: Màn hình chi tiết lượt nộp cần dữ liệu từ 4 tài nguyên. Phải gọi máy chủ mấy lần?
- **Trả lời:**
  - **Với REST thuần:** phải gọi **4 lần** tới 4 URI tương ứng (`/api/submissions/{id}`, `/api/assignments/{id}`, `/api/users/{studentCode}`, `/api/submissions/{id}/result`). Nếu gọi tuần tự và mỗi lượt đi–về (round trip) mất 100 ms thì tổng thời gian chờ ≈ **400 ms** (hạn chế **under-fetching**).
  - **Với GraphQL:** chỉ cần gọi **1 lần** (`POST /graphql`) bằng một truy vấn lồng (nested query) để máy chủ tự ghép 4 tài nguyên và trả về trong 1 lượt đi–về (≈ **100 ms**).

### Câu 3: Đã có REST rồi, khi nào mới đáng thêm GraphQL? Có nên bỏ REST không?
- **Trả lời:**
  - **Khi nào đáng thêm GraphQL:** khi hệ thống có nhiều màn hình/nhiều loại máy khách (web, iOS, Android), mỗi màn hình cần một tổ hợp dữ liệu khác nhau, dữ liệu có nhiều quan hệ lồng nhau, hoặc thiết bị di động bị hạn chế băng thông/độ trễ cao.
  - **Có nên bỏ REST không:** **Không.** REST và GraphQL cùng tồn tại. Giữ REST cho các thao tác cốt lõi (tạo/sửa/xóa tài nguyên, tải tệp `multipart`, API công khai cho bên thứ ba cần hợp đồng đơn giản, và các điểm cuối đọc cần tận dụng bộ nhớ đệm HTTP như `ETag`, `Cache-Control`, CDN).

---

## Phần B — Các câu hỏi Thử thách, Kiểm tra & Luyện tập trong bài

### 1. Thử thách (Slide 9–10): Màn hình chi tiết lượt nộp cần gọi REST mấy lần?
- **Đáp án đúng:** **C — 4 lần** (mỗi khối là một tài nguyên, một URI).
- **Lý do:**
  - Chọn **A (1 lần)** sai với REST thuần vì muốn gom cả 4 tài nguyên vào 1 URL như `/api/submission-detail/{id}` thì phải viết thêm điểm cuối chuyên biệt cho màn hình đó → gây **phình điểm cuối**.
  - Chọn **B (2 lần)** chưa đủ: dù máy chủ có hỗ trợ `?include=...` để gộp bài tập và lượt nộp thì vẫn còn thiếu thông tin sinh viên và điểm.
  - **Tổng thời gian chờ:** 4 lần gọi tuần tự × 100 ms/lượt ≈ **400 ms**.
- **Ví dụ 3 hạn chế của REST trên EduSubmit:**
  1. **Over-fetching (Truy xuất thừa):** Màn hình điện thoại chỉ cần `id`, `title`, `isOpen` nhưng `GET /api/assignments` trả cả `description`, `dueDate` và mảng `submissions` (596 byte thay vì 207 byte).
  2. **Under-fetching (Truy xuất thiếu):** Màn hình chi tiết lượt nộp phải gọi 4 endpoint REST khác nhau để ghép đủ tên bài tập, tên sinh viên, trạng thái lượt nộp và điểm.
  3. **Phình điểm cuối:** Mỗi màn hình mới phát sinh lại phải tạo thêm `/api/assignments/summary`, `/api/assignments/dashboard`, `/api/submission-detail/{id}`, `/api/v2/assignments`…

### 2. Kiểm tra (Slide 17): `[String]!` và `[String!]` khác nhau thế nào?
- **`[String]!`:**
  - Dấu `!` nằm **ngoài** `[ ]` → **danh sách không được phép `null`** (có thể là danh sách rỗng `[]`), nhưng **từng phần tử bên trong có thể `null`** (ví dụ: `["a", null, "b"]` là hợp lệ, còn `null` cho cả danh sách thì không).
- **`[String!]`:**
  - Dấu `!` nằm **bên trong** `[ ]` → **cả danh sách có thể là `null`**, nhưng nếu danh sách tồn tại thì **mọi phần tử bên trong bắt buộc khác `null`** (ví dụ: `null`, `[]`, `["a", "b"]` hợp lệ; `["a", null]` không hợp lệ).
- *(Mở rộng: `[String!]!` thì cả danh sách và từng phần tử đều không được phép `null`.)*

### 3. Kiểm tra (Slide 19): Bước nào trong 5 bước tương ứng với "đầu bếp nấu từng món" trong ví dụ quán ăn?
- **Trả lời:** **Bước 4 — Thực thi (gọi resolver cho từng trường)**.
- Trong 5 bước (`1. Nhận` → `2. Phân tích cú pháp` → `3. Kiểm tra` → `4. Thực thi` → `5. Trả về`), mỗi resolver là một hàm lấy/tính dữ liệu cho một trường cụ thể, tương ứng với đầu bếp phụ trách nấu từng món mà khách đã đánh dấu trên phiếu gọi món.

### 4. Kiểm tra (Slide 21): Chọn 2 tiêu chí REST thắng và 2 tiêu chí GraphQL thắng bằng ví dụ EduSubmit
- **2 tiêu chí REST thắng:**
  1. **Bộ nhớ đệm HTTP (HTTP Caching):** Trong EduSubmit, danh sách môn học hoặc thông tin bài tập công khai ít thay đổi dùng `GET /api/assignments/{id}` có thể cache ngay tại trình duyệt, proxy hoặc CDN bằng `ETag` và `Cache-Control`; trong khi GraphQL dùng `POST /graphql` nên không cache mặc định ở tầng HTTP.
  2. **Đường cong học tập & Hợp đồng đơn giản:** Với các thao tác cốt lõi của ứng dụng sinh viên (tạo bài tập, nộp bài `POST /api/assignments/{id}/submissions`), REST có cú pháp HTTP quen thuộc, tài liệu Swagger/OpenAPI rõ ràng, không cần đội phát triển học SDL hay viết resolver.
- **2 tiêu chí GraphQL thắng:**
  1. **Hình dạng dữ liệu (Tránh over-fetching):** Màn hình danh sách sinh viên trên điện thoại chỉ cần `id`, `title`, `isOpen`, còn bảng điều khiển giảng viên cần `id`, `title`, `dueDate`, `submissionCount`. GraphQL cho mỗi máy khách tự chọn trường trên cùng một điểm cuối `POST /graphql`.
  2. **Quan hệ tài nguyên (Tránh under-fetching):** Khi cần xem bài tập kèm các lượt nộp và thông tin sinh viên hoặc tổng hợp nhiều khối trên bảng điều khiển giảng viên, GraphQL cho phép lồng quan hệ trong 1 truy vấn duy nhất thay vì gọi 4 URL REST rời rạc.

### 5. Thử thách (Slide 24–25): Chọn REST hay GraphQL cho 4 tình huống kèm lý do

| Tình huống | Lựa chọn | Lý do |
|---|---|---|
| **A.** API công khai cho đối tác tra cứu danh sách môn học | **REST** | Bên thứ ba cần hợp đồng đơn giản, chuẩn HTTP dễ đọc tài liệu; dữ liệu ít thay đổi nên tận dụng tốt bộ nhớ đệm HTTP/CDN. |
| **B.** Ứng dụng di động sinh viên: 12 màn hình, mỗi màn hình ghép 3–5 tài nguyên | **GraphQL** | Nhiều màn hình với tổ hợp trường khác nhau; mạng di động băng thông hạn chế nên cần giảm dữ liệu thừa và giảm số lượt đi–về (1 truy vấn lồng thay vì 3–5 request). |
| **C.** Dịch vụ nhận tệp bài nộp (zip 20 MB) từ máy khách | **REST** | Tải tệp là thao tác cố định (`POST multipart/form-data`), không có nhu cầu "chọn trường" linh hoạt. |
| **D.** Bảng điều khiển giảng viên: lượt nộp, tỉ lệ chấm, sinh viên trễ hạn | **GraphQL** | Màn hình tổng hợp nhiều loại dữ liệu có quan hệ và giá trị tính toán, nhu cầu hiển thị của giao diện hay thay đổi. |

### 6. Nhiệm vụ (Slide 28): Áp dụng 5 câu hỏi thiết kế cho màn hình "Danh sách sách" của thư viện
1. **① Màn hình cần trường nào?** `id`, `title`, `author`, `year`, `genre` (hoặc trên điện thoại chỉ lấy `id`, `title`, `author`).
2. **② Kiểu và quan hệ là gì?**
   ```graphql
   type Book {
     id: ID!
     title: String!
     author: String!
     year: Int
     genre: String
   }
   ```
3. **③ Điểm vào ở đâu?** `type Query { books(genre: String): [Book!]! book(id: ID!): Book }`, qua `POST /graphql`.
4. **④ Resolver lấy dữ liệu từ đâu?** Đọc các thuộc tính từ `List<Book>` trong bộ nhớ (hoặc truy vấn bảng `Books` trong CSDL).
5. **⑤ Lỗi và giới hạn?** Nếu truy vấn rỗng, sai cú pháp, hoặc hỏi trường không có trong `Book` (ví dụ `price`) → trả HTTP `400` kèm mảng `errors`.

### 7. Kiểm tra (Slide 36): Nối 4 nấc trong `ExecuteQuery` với sơ đồ "Phân tích → Kiểm tra → Thực thi"

| Nấc trong `ExecuteQuery` (`BookGraphql`) | Bước trong sơ đồ đường đi truy vấn (Slide 19) |
|---|---|
| **Nấc 1:** `string.IsNullOrWhiteSpace(query)` | **Bước 1–2 (Nhận / Phân tích đầu vào):** Kiểm tra văn bản truy vấn có rỗng không. |
| **Nấc 2:** `ParseBookFields(query)` + `Count == 0` | **Bước 2 (Phân tích cú pháp):** Dùng Regex chuyển văn bản truy vấn thành danh sách tên trường cần lấy. |
| **Nấc 3:** Đối chiếu `supportedFields`, báo `unsupported` | **Bước 3 (Kiểm tra theo lược đồ):** Xác minh mọi trường được hỏi đều tồn tại trong lược đồ; sai tên trường dừng ngay tại đây. |
| **Nấc 4:** `ShapeBook(b, requestedFields)` | **Bước 4–5 (Thực thi resolver & Trả về):** Gọi hàm phân giải lấy đúng các khóa được hỏi và đóng gói vào `GraphqlResponse.FromData(...)`. |

### 8. Luyện tập PI 4.2 (Slide 47–48): Viết truy vấn cho 3 màn hình `BookGraphql` mở rộng

- **A — Màn hình "Kệ sách Web" trên điện thoại (chỉ tên sách thuộc thể loại Web):**
  ```graphql
  query {
    books(genre: "Web") {
      title
    }
  }
  ```
- **B — Màn hình chi tiết (tên, tác giả, năm của cuốn có `id` người dùng nhập, dùng variable):**
  ```graphql
  query ChiTiet($id: ID!) {
    book(id: $id) {
      title
      author
      year
    }
  }
  ```
  Kèm biến JSON:
  ```json
  { "variables": { "id": "3" } }
  ```
- **C — Nút "Thêm sách" (thêm "Clean Architecture" của "Robert C. Martin", nhận lại `id` và `title`):**
  ```graphql
  mutation {
    addBook(title: "Clean Architecture", author: "Robert C. Martin") {
      id
      title
    }
  }
  ```

### 9. Kiểm tra (Slide 51): 2 điểm KHÁC nhau giữa `BookGraphql` và `EduSubmit GraphQL`
1. **Tổ chức bộ thực thi:** `BookGraphql` viết hàm `static` (`ParseBookFields`, `ExecuteQuery`, `ShapeBook`) ngay trong `Program.cs`; còn `EduSubmit GraphQL` tách thành lớp riêng `SimpleGraphqlExecutor.cs` và khởi tạo một lần dùng lại.
2. **Trường tính toán (computed field) & điểm đối chiếu REST:** `EduSubmit GraphQL` có trường tính ra `submissionCount = assignment.Submissions.Count` (và định dạng `dueDate` từ `DateOnly`), đồng thời bổ sung `GET /api/assignments` để đo so sánh kích thước byte giữa REST và GraphQL (trong `BookGraphql` không có).

---

## Phần C — Bài tập cuối chương (Slide 61–63)

### BT1 · Thêm trường `maxPoints`
- **Đã cài đặt trực tiếp** trong `D:\Bai 4\EduSubmit`:
  - Thêm `int MaxPoints` vào `record Assignment` và dữ liệu mẫu trong `Submission.GraphqlApi/Program.cs`.
  - Thêm `"maxPoints"` vào `SupportedAssignmentFields` và nhánh `switch` của `ShapeAssignment` trong `SimpleGraphqlExecutor.cs`.
  - Thêm ca kiểm thử trong `Submission.GraphqlClient/Program.cs` (`bt1MaxPointsQuery`) và ca số 5 trong `requests.http`.

### BT2 · Truy vấn lồng (`assignments { submissions { studentCode status } }`)
- **Nguyên lý:** Thay vì Regex phẳng, dùng bộ phân tích đệ quy (Recursive Descent Parser): mỗi cặp `{ ... }` là một tập chọn (`SelectionSet`). Khi gặp dấu `{` con sau tên trường (như `submissions { ... }`), hàm `ParseSelectionSet()` gọi đệ quy chính nó để tạo cây trường (`Field(Name, Selection)`).
- **Giải pháp trên resolver (tham khảo Slide 62):**
  ```csharp
  // Khi gặp trường "submissions" có Selection con:
  "submissions" => assignment.Submissions
      .Select(s => ShapeSubmission(s, field.Selection!))
      .ToArray()
  ```

### BT3 · Đo hiệu năng 10 lần gọi REST và GraphQL (`id`, `title`)
- **Đã cài đặt trực tiếp** trong `Submission.GraphqlClient/Program.cs` (`BenchmarkTenCallsAsync`): thực hiện warmup rồi đo 10 lượt `GET /api/assignments` so với 10 lượt `POST /graphql` với truy vấn `{ assignments { id title } }`, tính tổng số byte truyền tải và tổng thời gian (ms).
- **Nhận xét lý thuyết (Slide 63):** Tổng byte của GraphQL nhỏ hơn nhiều lần (do bỏ qua `description`, `dueDate`, `maxPoints` và mảng `submissions`). Khi chạy cục bộ trên `localhost`, thời gian gần tương đương vì không có độ trễ mạng; nhưng trên mạng di động chậm, lượng byte ít hơn giúp giảm rõ rệt thời gian tải.

### BT4 · Lược đồ SDL cho Bảng điều khiển giảng viên (không cần cài đặt)
```graphql
type Assignment {
  id: ID!
  title: String!
  dueDate: String!
  submissionCount: Int!
  gradedRate: Float!         # Tỉ lệ bài đã chấm (0..1)
  lateStudents: [Student!]!  # Danh sách sinh viên nộp trễ hoặc chưa nộp quá hạn
}

type Student {
  code: String!
  fullName: String!
}

type Query {
  dashboard(courseId: ID!): [Assignment!]!
}

# Màn hình bảng điều khiển giảng viên gọi một truy vấn duy nhất:
# query {
#   dashboard(courseId: "PTUDPT") {
#     title
#     submissionCount
#     gradedRate
#     lateStudents { code fullName }
#   }
# }
```

---

## Phần D — 7 Câu hỏi ôn tập và thảo luận cuối chương 4 (Slide 67)

### Câu 1: Cho ví dụ over-fetching và under-fetching trong API quản lý bài tập; nêu rõ cần gì, nhận gì.
- **Over-fetching (Truy xuất thừa):**
  - **Cần gì:** Màn hình danh sách bài tập trên điện thoại của sinh viên chỉ cần hiển thị 3 trường: `id`, `title`, `isOpen`.
  - **Nhận gì (REST):** Gọi `GET /api/assignments` nhưng máy chủ trả về toàn bộ DTO gồm cả `description`, `dueDate`, `maxPoints` và toàn bộ mảng `submissions` lồng bên trong. Dữ liệu thừa bị bỏ đi gây tốn băng thông và pin.
- **Under-fetching (Truy xuất thiếu):**
  - **Cần gì:** Màn hình chi tiết lượt nộp của giảng viên cần 4 nhóm thông tin: tiêu đề bài tập, mã & họ tên sinh viên, trạng thái lượt nộp, và điểm chấm.
  - **Nhận gì (REST):** Gọi `GET /api/submissions/{id}` chỉ có thông tin cơ bản của lượt nộp (thiếu tên bài tập, tên sinh viên, kết quả chấm), buộc máy khách phải gọi thêm 3 API khác (`/api/assignments/{id}`, `/api/users/{code}`, `/api/submissions/{id}/result`) — tổng cộng 4 lượt đi–về mới đủ dữ liệu dựng màn hình.

### Câu 2: Vẽ sơ đồ và giải thích vai trò lược đồ, truy vấn, bộ phân giải trong một yêu cầu.

```mermaid
flowchart LR
    Client["Máy khách"] -->|"1. Gửi Truy vấn (Query)<br/>POST /graphql"| Server["Máy chủ GraphQL"]
    Server -->|"2. Phân tích & Kiểm tra<br/>theo Lược đồ (Schema)"| Validate{"Hợp lệ?"}
    Validate -->|"Sai tên trường / sai kiểu"| Err["Trả về 400 + errors<br/>(chưa gọi resolver)"]
    Validate -->|"Đúng hợp đồng"| Exec["3. Gọi Bộ phân giải (Resolver)<br/>cho từng trường được hỏi"]
    Exec -->|"4. Gom kết quả đúng hình dạng"| Resp["Trả về 200 + data JSON"]
    Resp --> Client
```

- **Lược đồ (Schema):** Đóng vai trò **hợp đồng** giữa máy chủ và máy khách, định nghĩa các kiểu dữ liệu (`type Assignment`), trường, kiểu trả về (`!`, `[ ]`), và các điểm vào (`Query`, `Mutation`). Nhờ lược đồ chặt, máy chủ từ chối truy vấn sai ngay từ bước kiểm tra trước khi chạm tới dữ liệu.
- **Truy vấn (Query):** Văn bản do máy khách gửi lên để **chọn đúng các trường và quan hệ cần lấy**, quyết định hình dạng JSON phản hồi.
- **Bộ phân giải (Resolver):** Các hàm phía máy chủ chịu trách nhiệm **lấy hoặc tính toán giá trị cho từng trường** (từ bộ nhớ, CSDL hoặc dịch vụ khác) và chỉ chạy cho những trường mà truy vấn yêu cầu.

### Câu 3: Giải thích `!` và `[Type!]!` trong SDL, cho ví dụ.
- **Dấu `!` (Non-Null):** Khẳng định giá trị tại vị trí đó **không bao giờ được phép là `null`**. Nếu resolver trả `null` cho trường có `!`, GraphQL xem đó là lỗi thực thi.
- **`[Type!]!`:** Có 2 dấu `!`:
  - `!` bên ngoài `[ ]`: **bản thân danh sách không được `null`** (phải là một mảng, có thể là mảng rỗng `[]`).
  - `!` bên trong `[ ]`: **mỗi phần tử trong mảng không được `null`**.
- **Ví dụ trong EduSubmit:**
  ```graphql
  type Assignment {
    id: ID!                     # Luôn có id, không được null
    title: String!              # Luôn có tiêu đề, không được null
    description: String         # Không có ! -> có thể null
    submissions: [Submission!]! # Luôn trả về mảng (có thể []), mọi phần tử đều là Submission hợp lệ (không có phần tử null)
  }
  ```

### Câu 4: Trình bày vấn đề N+1; khi nào xảy ra; giải quyết bằng gì.
- **Khái niệm & Khi nào xảy ra:** Xảy ra khi thực thi truy vấn lồng có danh sách cha–con, ví dụ `{ assignments { title submissions { status } } }`.
  - Máy chủ chạy **1 truy vấn** lấy danh sách $N$ bài tập (`SELECT * FROM Assignments`).
  - Sau đó, resolver của trường `submissions` chạy cho từng bài tập trong $N$ bài tập → phát sinh thêm **$N$ truy vấn** (`SELECT * FROM Submissions WHERE AssignmentId = 1`, `= 2`, …, `= N`).
  - Tổng cộng tốn **$N + 1$ lượt gọi CSDL**, làm chậm hệ thống nghiêm trọng khi $N$ lớn.
- **Giải quyết bằng gì:** Dùng **DataLoader** (cơ chế gom nhóm và đệm theo từng lượt thực thi). Thay vì gọi CSDL ngay cho từng bài tập, DataLoader thu thập tất cả `AssignmentId` trong lượt đó và gộp thành **1 truy vấn duy nhất** (`WHERE AssignmentId IN (1, 2, ..., N)`), giảm từ $N + 1$ lần xuống còn **2 lần** gọi CSDL. (Thư viện Hot Chocolate trong .NET tích hợp sẵn DataLoader.)

### Câu 5: Truy vấn có trường không hỗ trợ thì API trả gì? Vì sao không trả hết để máy khách tự lọc?
- **API trả gì:** Máy chủ từ chối truy vấn ở bước kiểm tra theo lược đồ (chưa chạy resolver) và trả về phản hồi lỗi (trong bản học tập: HTTP `400 Bad Request` kèm `{ "data": null, "errors": ["Truong khong ho tro: ..."] }`; trong chuẩn GraphQL có thể kèm `message`, `locations`, `path`).
- **Vì sao không trả hết để máy khách tự lọc:**
  1. **Tốn băng thông và pin (quay lại chính vấn đề over-fetching):** Dữ liệu thừa vẫn bị truyền qua mạng rồi mới vứt bỏ ở trình duyệt/điện thoại.
  2. **Lộ dữ liệu nhạy cảm & vi phạm hợp đồng:** Một số thuộc tính nội bộ trong bộ nhớ/CSDL (như mật khẩu băm, ghi chú nội bộ giảng viên) không được phép công bố ra ngoài lược đồ.
  3. **Tốn tài nguyên máy chủ:** Phải tính toán hoặc truy vấn cả những trường không ai dùng đến (ví dụ trường tính toán nặng hoặc truy vấn bảng liên kết).

### Câu 6: Ứng dụng di động 12 màn hình, mỗi màn hình 3–5 tài nguyên, băng thông hạn chế: chọn gì, vì sao?
- **Lựa chọn:** **GraphQL**.
- **Lý do:**
  1. **Giảm lượt đi–về (giải under-fetching):** Mỗi màn hình ghép 3–5 tài nguyên; nếu dùng REST phải gọi 3–5 request, chịu độ trễ mạng di động cộng dồn rất lớn, trong khi GraphQL gộp thành 1 truy vấn lồng duy nhất.
  2. **Giảm kích thước gói tin (giải over-fetching):** Mạng di động băng thông hạn chế, GraphQL chỉ trả đúng các trường màn hình hiển thị (tránh tải các trường mô tả dài hoặc mảng con dư thừa).
  3. **Tránh phình điểm cuối:** 12 màn hình với 12 tổ hợp dữ liệu khác nhau có thể dùng chung 1 điểm cuối `/graphql`; đội làm app di động tự điều chỉnh truy vấn mà không phải chờ backend viết 12 endpoint riêng.

### Câu 7: Đề xuất 3 chiến lược bảo vệ máy chủ GraphQL khỏi truy vấn quá sâu, quá nặng.
1. **Giới hạn độ sâu truy vấn (Query Depth Limiting):** Đặt ngưỡng độ sâu lồng nhau tối đa (ví dụ `maxDepth = 4` hoặc `5`). Nếu kẻ tấn công gửi truy vấn lồng vòng lặp sâu như `assignment -> submissions -> student -> submissions -> ...`, máy chủ từ chối ngay ở bước kiểm tra trước khi thực thi.
2. **Giới hạn độ phức tạp / chi phí truy vấn (Query Complexity / Cost Analysis) & Phân trang bắt buộc:** Gán trọng số cho từng trường/danh sách (trường lồng hoặc danh sách không phân trang có chi phí cao) và từ chối truy vấn vượt ngưỡng điểm cho phép; đồng thời bắt buộc tham số phân trang (`first`/`limit`) cho mọi danh sách lớn.
3. **Giới hạn thời gian thực thi & Truy vấn định danh trước (Execution Timeout & Persisted Queries):** Ngắt các truy vấn chạy quá thời gian cho phép (ví dụ 5 giây), bật giới hạn tần suất theo chi phí (rate limiting), và với ứng dụng chính thức có thể chỉ cho phép chạy các truy vấn đã đăng ký trước (Persisted Queries) nhằm chặn truy vấn tùy ý gây quá tải CPU/CSDL.
