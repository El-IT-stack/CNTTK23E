# Báo cáo Thực hành Bài 4: Các kiểu API phía máy khách — REST và GraphQL

**Học phần:** Phát triển ứng dụng phân tán  
**Sinh viên thực hiện:** Phan Quang Tùng  
**Mã sinh viên:** DTC245200250  
**Lớp:** K23.K1.D2.2627.CNTT K23E  

---

## 1. Trả lời câu hỏi đầu giờ & Lý thuyết trọng tâm

### 1.1. Ba câu hỏi đầu giờ (Slide 3 & Slide 66)

1. **Cùng một danh sách bài tập, điện thoại cần 2 trường, trang giảng viên cần 5 trường. Một API có phục vụ được cả hai mà không thừa, không thiếu?**
   - **Được**, nếu sử dụng **GraphQL**. Cả hai màn hình đều gửi yêu cầu tới cùng một điểm cuối `POST /graphql`, nhưng tự mô tả chính xác các trường cần thiết trong nội dung truy vấn: điện thoại chỉ hỏi `{ id title }`, còn trang giảng viên hỏi `{ id title dueDate isOpen submissionCount }`. Máy chủ phân giải và trả về đúng hình dạng JSON mà từng màn hình đã hỏi, không thừa và không thiếu trường nào.
2. **Màn hình chi tiết lượt nộp cần dữ liệu từ 4 tài nguyên (`assignments`, `users`, `submissions`, `result`). Phải gọi máy chủ mấy lần?**
   - **REST thuần:** Cần **4 lượt đi–về (round trips)** tới 4 URI khác nhau (`/api/assignments/2`, `/api/users/SV001`, `/api/submissions/{id}`, `/api/submissions/{id}/result`), tốn khoảng $4 \times 100\text{ ms} = 400\text{ ms}$ nếu gọi tuần tự (đây là hạn chế **under-fetching**).
   - **GraphQL:** Chỉ cần **1 lượt đi–về duy nhất** bằng một truy vấn lồng các quan hệ, máy chủ tự ghép dữ liệu rồi trả về trong 1 phản hồi JSON ($\approx 100\text{ ms}$).
3. **Đã có REST rồi, khi nào mới đáng thêm GraphQL? Có nên bỏ REST không?**
   - Đáng thêm GraphQL khi ứng dụng có **nhiều màn hình, nhiều loại thiết bị (web, di động băng thông hạn chế)** và mỗi màn hình cần tổ hợp dữ liệu lồng nhau từ nhiều tài nguyên khác nhau.
   - **Không bỏ REST:** REST vẫn vượt trội cho các thao tác cốt lõi (tạo, sửa, xóa tài nguyên, tải tệp `multipart`, hoặc đọc từng tài nguyên cố định cần tận dụng HTTP caching/CDN và mã trạng thái chuẩn `201 Created`, `404 Not Found`).

### 1.2. Ánh xạ Lược đồ SDL $\leftrightarrow$ Code C# và Sự khác biệt giữa 2 bài thực hành

- **Lược đồ SDL (hợp đồng)** $\leftrightarrow$ **`record` C# (cài đặt):** Ví dụ `id: ID!` $\leftrightarrow$ `int Id`, `title: String!` $\leftrightarrow$ `string Title`, `books: [Book!]!` $\leftrightarrow$ `List<Book>`. Trong đó `!` biểu thị không được `null`, còn `[Type!]!` nghĩa là danh sách không `null` và mọi phần tử bên trong cũng không `null` (nhưng có thể là danh sách rỗng `[]`).
- **Hai điểm khác biệt chính từ `BookGraphql` (Phần 2) sang `EduSubmit GraphQL` (Phần 3):**
  1. Tách logic phân tích/thực thi truy vấn từ hàm `static` trong `Program.cs` thành lớp riêng **`SimpleGraphqlExecutor.cs`**.
  2. Bổ sung trường **tính toán động (computed field)** **`submissionCount`** (`assignment.Submissions.Count`) không tồn tại trực tiếp như cột cố định của bản ghi nhưng do resolver tính ra phía máy chủ; đồng thời có thêm `GET /api/assignments` kiểu REST để đo đạc và so sánh thực tế hiệu quả băng thông.

---

## 2. Thiết kế & Giải thích (Tiêu chí 3 — Slide 52 & Slide 64)

### 2.1. Thiết kế (5 câu hỏi thiết kế cho EduSubmit GraphQL)

1. **Màn hình cần trường nào?**
   - Màn hình danh sách trên ứng dụng sinh viên: `id`, `title`, `isOpen`.
   - Màn hình bảng điều khiển giảng viên: `id`, `title`, `dueDate`, `submissionCount` (và trường mở rộng BT1: `maxPoints`).
2. **Kiểu dữ liệu và quan hệ là gì?**
   - Kiểu `Assignment` gồm: `id: ID!`, `title: String!`, `description: String`, `dueDate: String`, `isOpen: Boolean!`, `maxPoints: Int!`, `submissionCount: Int!`.
   - Quan hệ: Một `Assignment` chứa danh sách `Submissions: List<Submission>` (`studentCode: String!`, `status: String!`).
3. **Điểm vào (Entry point) ở đâu?**
   - Trường gốc `Query.assignments: [Assignment!]!` (không tham số trong bản thực hành cơ bản), tiếp nhận qua một điểm cuối HTTP duy nhất: `POST /graphql`.
4. **Resolver lấy dữ liệu từ đâu?**
   - 5 trường đọc thẳng thuộc tính có sẵn từ đối tượng `Assignment` trong bộ nhớ (`id`, `title`, `description`, `isOpen`, `maxPoints`).
   - Trường định dạng: `dueDate` chuyển từ `DateOnly` sang chuỗi `"yyyy-MM-dd"` khớp kiểu `String` trong lược đồ.
   - Trường tính ra: `submissionCount` tính từ `assignment.Submissions.Count`, giúp máy khách không phải tải toàn bộ mảng `submissions` về tự đếm.
5. **Lỗi và giới hạn xử lý thế nào?**
   - Truy vấn rỗng (`""` hoặc sai khóa JSON làm `Query == null`), sai cấu trúc `assignments { ... }`, hoặc hỏi trường không có trong `SupportedAssignmentFields` (phân biệt hoa thường `StringComparer.Ordinal`) $\rightarrow$ dừng trước khi chạm dữ liệu/resolver và trả **`400 Bad Request`** với `{ "data": null, "errors": [...] }`.
   - Truy vấn hợp lệ $\rightarrow$ **`200 OK`** với `{ "data": { "assignments": [...] }, "errors": null }`.
   - Thiếu `Content-Type: application/json` $\rightarrow$ **`415 Unsupported Media Type`**; gọi sai phương thức `GET /graphql` $\rightarrow$ **`405 Method Not Allowed`**.

### 2.2. Vì sao phía Server dùng `Dictionary<string, object?>` và phía Client dùng `JsonElement`?

- **Phía Server dùng `Dictionary<string, object?>` (trong `ShapeBook` và `ShapeAssignment`):**
  - Trong GraphQL, hình dạng JSON trả về thay đổi linh hoạt theo danh sách trường mà từng máy khách gửi lên. Nếu dùng một `record` hay DTO C# có sẵn đầy đủ thuộc tính, khi tuần tự hóa sang JSON, các trường không được hỏi vẫn xuất hiện với giá trị `null` hoặc giá trị mặc định, làm hỏng nguyên tắc *"không gửi dữ liệu thừa"* của GraphQL.
  - Ngược lại, `Dictionary<string, object?>` cho phép thêm động **chính xác các khóa (key) có trong `requestedFields`**. Nhờ vậy, khi ASP.NET Core tuần tự hóa sang JSON, kết quả chỉ chứa đúng các trường mà truy vấn đã yêu cầu.
  - Ngoài ra, trên lớp phản hồi `GraphqlResponse`, thuộc tính `HasErrors` được gắn **`[JsonIgnore]`** (khắc phục lỗi ở Slide 38) để JSON trả về chỉ gồm đúng 2 khóa chuẩn `{ "data": ..., "errors": ... }`.

- **Phía Client dùng `JsonElement?` (trong `record GraphqlResponse(JsonElement? Data, string[]? Errors)`):**
  - Vì cùng một endpoint `POST /graphql` có thể trả về nhiều cấu trúc JSON hoàn toàn khác nhau cho từng màn hình (màn hình 3 trường, màn hình 4 trường, truy vấn BT1 `maxPoints`, v.v.), máy khách không thể (và không nên) định nghĩa hàng loạt DTO cố định tương ứng với mọi biến thể truy vấn.
  - Kiểu **`JsonElement`** của `System.Text.Json` giúp máy khách đọc và hiển thị bất kỳ hình dạng JSON động nào do máy chủ trả về, sau khi đã kiểm tra mã trạng thái HTTP (`IsSuccessStatusCode`) và mảng `Errors`.

### 2.3. Nên dùng REST hay GraphQL cho EduSubmit?

Hệ thống EduSubmit áp dụng chiến lược **kết hợp cả REST, SignalR và GraphQL** trên cùng một kho dữ liệu — chọn công nghệ theo nhu cầu của từng màn hình thay vì ép tất cả về một chuẩn duy nhất:

- **Dùng REST (Bài 2)** cho các thao tác cốt lõi cần hợp đồng chặt chẽ, ít thay đổi hình dạng và mang tính hành động/ghi dữ liệu:
  - Tạo bài tập mới, sinh viên nộp bài (`POST /api/submissions` trả `201 Created + Location`), tra cứu trạng thái chi tiết một lượt nộp (`GET /api/submissions/{id}` trả `200`/`404`), hoặc tải tệp đính kèm. Dữ liệu GET đơn lẻ tận dụng tốt bộ nhớ đệm HTTP (ETag, `Cache-Control`, CDN).
- **Dùng SignalR (Bài 3)** cho màn hình theo dõi trạng thái chấm bài tự động để máy chủ chủ động đẩy sự kiện (`received -> processing -> graded`) theo thời gian thực.
- **Dùng GraphQL (Bài 4)** cho các **màn hình đọc và tổng hợp dữ liệu có nhiều biến thể hiển thị**:
  - Ứng dụng di động sinh viên chỉ cần 3 trường gọn nhẹ (`id, title, isOpen`), tránh **over-fetching** mảng `submissions` lớn.
  - Bảng điều khiển giảng viên cần tổ hợp các trường tính toán (`dueDate, submissionCount, maxPoints, ...`) trong một lượt gọi duy nhất tới `/graphql`, giải quyết **under-fetching** và tránh làm **phình điểm cuối** (`/summary`, `/dashboard`, `/v2/...`).

---

## 3. Kết quả chạy & Minh chứng (Tiêu chí 1 & 2 — Slide 40, 59, 64)

### 3.1. Phần 2: Giải pháp `BookGraphql` (Cổng `5200`)

#### Bước 1: Khởi tạo solution & Build 0 lỗi (`bookgraphql-build.png`)
![BookGraphql Build](anh/bookgraphql-build.png)
- **Thấy:** `dotnet build BookGraphql.slnx` biên dịch cả `BookGraphql.Api` và `BookGraphql.Client` thành công với `0 Warning(s), 0 Error(s)`.
- **Giải thích:** Hai tiến trình hoàn toàn độc lập, không cần cài thêm gói NuGet ngoài (chỉ dùng Minimal API và `HttpClient`/`System.Text.Json` sẵn có của .NET 10).

#### Bước 2–8: Chạy thật 2 tiến trình và 3 truy vấn (`bookgraphql-client.png`)
![BookGraphql Client](anh/bookgraphql-client.png)
- **Thấy:** Máy khách gửi cả 3 truy vấn đến cùng một URL `POST http://localhost:5200/graphql`:
  1. Truy vấn rút gọn (`id title`): Mỗi cuốn sách trong JSON chỉ có 2 khóa (`id`, `title`).
  2. Truy vấn đầy đủ (`id title author year genre`): Mỗi cuốn sách có đầy đủ cả 5 khóa.
  3. Truy vấn lỗi (hỏi trường `price`): Máy chủ từ chối với HTTP `400`, máy khách in thông báo `Loi 400: Truong khong ho tro: price...` mà không bị sập.

#### Kiểm thử `BookGraphql/requests.http` & Phá thử (`bookgraphql-http.png`)
![BookGraphql HTTP Tests](anh/bookgraphql-http.png)
- **Thấy:** Toàn bộ 9 ca trong `BookGraphql/requests.http` đều trả về mã HTTP và cấu trúc JSON chuẩn xác (`200`, `400`, `405`, `415`), đồng thời máy khách xử lý ngoại lệ `HttpRequestException` an toàn khi máy chủ tắt.

---

### 3.2. Phần 3: Giải pháp `GraphqlSubmissionSystem` — EduSubmit GraphQL (Cổng `5000`)

#### Build giải pháp 0 lỗi (`edusubmit-build.png`)
![EduSubmit Build](anh/edusubmit-build.png)
- **Thấy:** `dotnet build GraphqlSubmissionSystem.slnx` biên dịch `Submission.GraphqlApi` (gồm `Program.cs` và `SimpleGraphqlExecutor.cs`) cùng `Submission.GraphqlClient` với `0 Warning(s), 0 Error(s)`.

#### Chạy máy khách EduSubmit: 2 màn hình, BT1 `maxPoints`, lỗi `score`, so sánh byte & BT3 (`edusubmit-client.png`)
![EduSubmit Client](anh/edusubmit-client.png)
- **Thấy:**
  1. **Màn hình danh sách sinh viên:** Chỉ lấy `id`, `title`, `isOpen` $\rightarrow$ phản hồi chỉ gồm 3 khóa cần thiết.
  2. **Màn hình bảng điều khiển giảng viên:** Lấy `id`, `title`, `dueDate`, `submissionCount` $\rightarrow$ `submissionCount` trả về đúng `2`, `1`, `0` do máy chủ tự tính.
  3. **BT1 (`maxPoints`):** Truy vấn `{ assignments { id title maxPoints } }` hoạt động trơn tru, trả `maxPoints: 10` cho cả 3 bài tập.
  4. **Truy vấn lỗi (`score`):** Máy chủ chặn tại nấc 3 kiểm tra lược đồ và trả `400 Bad Request`; máy khách bắt lỗi sạch sẽ không sập.
  5. **Đo kích thước phản hồi thực tế (màn hình danh sách):**
     - `REST GET /api/assignments` (trả đủ mọi trường): **647 byte**.
     - `GraphQL POST /graphql` (chọn `id, title, isOpen`): **189 byte** $\rightarrow$ **giảm 70,8%** dung lượng mạng ngay trên dữ liệu mẫu 3 bài tập.
  6. **BT3 (Đo hiệu năng 10 lần gọi `id, title`):**
     - `REST x10`: **6.470 byte**, tổng thời gian **7,54 ms**.
     - `GraphQL x10`: **1.460 byte**, tổng thời gian **10,80 ms** (giảm **~4,43 lần** lưu lượng dữ liệu truyền qua mạng).

#### Kiểm thử 13+ ca `GraphqlSubmissionSystem/requests.http` & Phá thử (`edusubmit-http-phathu.png`)
![EduSubmit HTTP and Break Tests](anh/edusubmit-http-phathu.png)
- **Thấy:** Đầy đủ các ca kiểm thử từ `GET /`, `GET /api/assignments`, 2 truy vấn màn hình chuẩn, truy vấn `BT1 maxPoints`, đến toàn bộ các kịch bản lỗi `400`/`405`/`415` và kiểm thử phá thử từ Slide 60.

---

## 4. Bảng Phá thử (Tiêu chí 4 — Slide 41, Slide 60, Slide 64)

### 4.1. Bảng phá thử `EduSubmit GraphQL` (8 ca chạy thật đối chiếu Slide 60)

| # | Thao tác (`requests.http`) | Dự đoán | Kết quả chạy thật | Giải thích |
|---:|---|---|---|---|
| **1** | `{ assignments { Title } }` | Lỗi `400` vì viết hoa chữ `T` không khớp lược đồ | **`HTTP 400`** `"Truong khong ho tro: Title. Cac truong ho tro: ..."` | Danh sách `SupportedAssignmentFields` dùng `StringComparer.Ordinal` nên **phân biệt hoa thường** tuyệt đối |
| **2** | `{ assignments { title submissions { status } } }` | Lỗi `400` vì bản cơ bản chỉ dùng Regex một cấp | **`HTTP 400`** `"Truy van can co dang: query { assignments { id title } }."` | Bản `SimpleGraphqlExecutor` dùng Regex `[A-Za-z\s]+?` bên trong một cặp `{ }`, **chưa hỗ trợ truy vấn lồng** (đây là nội dung mở rộng BT2) |
| **3** | `{ assignment(id: 1) { title } }` | Lỗi `400` do sai tên trường gốc và chứa tham số `(id: 1)` | **`HTTP 400`** `"Truy van can co dang: query { assignments { id title } }."` | Regex chỉ khớp chuỗi `assignments { ... }` không có tham số; bản tối giản **chưa hỗ trợ argument** |
| **4** | `{ assignments { id id title } }` | Thành công `200`, nhưng trường `id` bị lọc trùng | **`HTTP 200`** Trả về `{"id":1,"title":"..."}`, `id` chỉ xuất hiện 1 lần | Trong `ParseAssignmentFields`, hàm `.Distinct(StringComparer.Ordinal)` tự động loại bỏ tên trường bị hỏi lặp lại |
| **5** | `query { banana { id } assignments { id } }` | Thành công `200`, bỏ qua `banana` và chỉ lấy `assignments` | **`HTTP 200`** Trả về `{"data":{"assignments":[{"id":1},{"id":2},{"id":3}]}}` | Regex tìm kiếm khớp cụm `assignments { ... }` bất chấp khối `banana { id }` đứng trước — minh chứng vì sao dự án thật cần **parser/AST chuẩn** như Hot Chocolate |
| **6** | `POST /graphql` thiếu/sai `Content-Type: text/plain` | Lỗi `415 Unsupported Media Type` từ ASP.NET Core | **`HTTP 415`** (Unsupported Media Type, thân rỗng) | Minimal API model binding yêu cầu `Content-Type: application/json` trước khi chạy vào hàm xử lý |
| **7** | `GET /graphql?query={assignments{id}}` | Lỗi `405 Method Not Allowed` | **`HTTP 405`** (Method Not Allowed) | Server chỉ ánh xạ tuyến `app.MapPost("/graphql", ...)` theo đặc tả |
| **8** | `POST /graphql` với thân JSON sai khóa `{"q": "..."}` | Lỗi `400` do `Query` bị gán `null` | **`HTTP 400`** `"Truy van GraphQL khong duoc rong."` | Tên thuộc tính record là `Query`, khóa `"q"` không khớp nên binding ra `null` và bị chặn ngay tại **nấc 1** của `Execute` |

### 4.2. Bảng phá thử bổ sung trên `BookGraphql` (Slide 41)

| Thao tác | Dự đoán | Kết quả thật | Giải thích |
|---|---|---|---|
| Truy vấn `{ books { Title } }` | Lỗi `400` do viết hoa | `400 "Truong khong ho tro: Title..."` | Phân biệt hoa thường (`Ordinal`) |
| `{ book(id: 3) { title } }` | Lỗi `400` do chưa có argument | `400 "Truy van can co dang: ..."` | Bản tối giản dùng Regex cho `books { ... }` |
| Thân `{ "query": "" }` | Lỗi `400` truy vấn rỗng | `400 "Truy van GraphQL khong duoc rong."` | Bị chặn ngay tại nấc 1 (`IsNullOrWhiteSpace`) |
| Tắt máy chủ rồi chạy `BookGraphql.Client` | Báo lỗi kết nối bị từ chối, không crash chưa bắt ngoại lệ | Bắt `HttpRequestException: No connection could be made... (localhost:5200)` | Hai tiến trình tách biệt giao tiếp qua mạng HTTP |

---

## 5. Bài tập cuối chương (BT1 – BT4, Slide 61–63)

### BT1 (Dễ): Thêm trường `maxPoints` *(Đã cài đặt & chạy kiểm thử)*
- Đã thêm thuộc tính `int MaxPoints` vào `record Assignment`, gán `MaxPoints: 10` cho dữ liệu mẫu, bổ sung `"maxPoints"` vào `SupportedAssignmentFields` và biểu thức `switch` trong `SimpleGraphqlExecutor.ShapeAssignment`.
- Đã kiểm thử bằng `requests.http` (ca số 5) và `Submission.GraphqlClient` với truy vấn `query { assignments { id title maxPoints } }` $\rightarrow$ trả về chính xác `200 OK` và trường `maxPoints` trên mỗi bài tập.

### BT2 (Khó): Nguyên lý xử lý truy vấn lồng (`assignments { submissions { studentCode status } }`)
- Để hỗ trợ truy vấn lồng nhiều cấp như `LoiGiai` (Slide 62), ta thay thế biểu thức chính quy phẳng `Regex` bằng **bộ phân tích cú pháp đệ quy (Recursive Descent Parser)**:
  1. Tách chuỗi thành danh sách token (`{`, `}`, `(`, `)`, `:`, tên trường, chuỗi, số).
  2. Xây dựng hàm `ParseSelectionSet()`:
     ```csharp
     List<Field> ParseSelectionSet()
     {
         Expect("{");
         var fields = new List<Field>();
         while (Peek != "}") fields.Add(ParseField()); // ParseField tự gọi lại ParseSelectionSet() nếu gặp '{'
         Expect("}");
         return fields;
     }
     ```
  3. Tại resolver của nhánh `"submissions"`, gọi đệ quy hàm `Shape(s, field.Selection!)` cho từng phần tử `Submission` để tạo cấu trúc JSON lồng khớp đúng các trường con được chọn (`studentCode`, `status`).

### BT3 (Vừa): Đo hiệu năng 10 lần gọi REST và GraphQL *(Đã cài đặt & chạy thật)*
Kết quả đo trực tiếp bằng `Stopwatch` và đếm byte UTF-8 trong `Submission.GraphqlClient` (sau 1 lượt warmup):

| Cơ chế (10 lần gọi lấy `id, title`) | Tổng dung lượng nhận (Byte) | Tổng thời gian (ms) | Nhận xét |
|---|---:|---:|---|
| **REST** `GET /api/assignments` | **6.470 byte** | **7,54 ms** | Phản hồi chứa cả `description`, `dueDate`, `isOpen`, `maxPoints` và mảng `submissions` không dùng tới |
| **GraphQL** `POST /graphql` | **1.460 byte** | **10,80 ms** | Dung lượng mạng **nhỏ hơn ~4,43 lần**. Thời gian trên localhost nhỉnh hơn ~3 ms do server chạy thêm bước phân tích chuỗi truy vấn và tạo Dictionary động; nhưng trên mạng Internet/di động thực tế, việc tiết kiệm 4–5 lần dung lượng giúp tổng thời gian tải giảm mạnh hơn nhiều |

### BT4 (Thiết kế): Lược đồ SDL cho Bảng điều khiển giảng viên (Slide 63)

```graphql
type Assignment {
  id: ID!
  title: String!
  dueDate: String!
  submissionCount: Int!
  gradedRate: Float!        # Tỉ lệ lượt nộp đã chấm (0.0 .. 1.0)
  lateStudents: [Student!]! # Danh sách sinh viên nộp trễ hạn
}

type Student {
  code: String!
  fullName: String!
}

type Query {
  dashboard(courseId: ID!): [Assignment!]!
}
```

**Truy vấn cho bảng điều khiển chỉ cần 1 lượt đi–về:**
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

## 6. Câu hỏi Ôn tập và Thảo luận (Slide 67)

1. **Cho ví dụ over-fetching và under-fetching trong API quản lý bài tập (nêu rõ cần gì, nhận gì):**
   - *Over-fetching:* Màn hình danh sách điện thoại chỉ **cần** 3 trường (`id`, `title`, `isOpen`), nhưng `GET /api/assignments` **nhận** đủ 7 trường gồm cả `description`, `dueDate`, `maxPoints` và mảng `submissions` (647 byte thay vì 189 byte).
   - *Under-fetching:* Màn hình chi tiết lượt nộp **cần** thông tin bài tập, sinh viên, lượt nộp và điểm, nhưng REST **trả về** rải rác ở 4 URI khác nhau nên máy khách phải gọi 4 lần và tự ghép.
2. **Vai trò của Lược đồ, Truy vấn và Bộ phân giải trong một yêu cầu GraphQL:**
   - **Lược đồ (Schema):** Hợp đồng quy định có những kiểu dữ liệu nào, trường nào hợp lệ và điểm vào nào được hỏi; dùng ở bước **kiểm tra** trước khi chạm vào dữ liệu.
   - **Truy vấn (Query):** Văn bản máy khách gửi lên qua `POST /graphql` mô tả chính xác cây trường muốn nhận.
   - **Bộ phân giải (Resolver):** Hàm phía máy chủ lấy hoặc tính toán giá trị thực tế cho từng trường đã qua bước kiểm tra, sau đó gom lại thành phản hồi JSON.
3. **Giải thích `!` và `[Type!]!` trong SDL:**
   - `!` nghĩa là **non-nullable** (giá trị không bao giờ được `null`).
   - `[Type!]!` nghĩa là: bản thân danh sách không được `null` (luôn là một mảng, có thể là `[]` rỗng), **và** mọi phần tử bên trong danh sách đều phải là một đối tượng `Type` hợp lệ, không được là `null`. Ví dụ: `submissions: [Submission!]!`.
4. **Vấn đề N+1 là gì, khi nào xảy ra và giải quyết bằng gì?**
   - Xảy ra khi truy vấn lồng dạng danh sách: ví dụ lấy `N` bài tập (1 truy vấn `SELECT * FROM Assignments`), sau đó với mỗi bài tập resolver lại gọi riêng lẻ 1 truy vấn CSDL để lấy `submissions` của bài đó $\rightarrow$ tổng cộng **N + 1** lượt truy vấn CSDL.
   - **Giải pháp:** Dùng mẫu **DataLoader** (tích hợp sẵn trong Hot Chocolate) để gom toàn bộ khóa ngoại trong một lượt thực thi thành **1 câu truy vấn gộp** (`WHERE AssignmentId IN (1, 2, 3)`), giảm từ N+1 lần xuống còn 2 lần.
5. **Truy vấn có trường không hỗ trợ thì API trả gì? Vì sao không trả hết dữ liệu để máy khách tự lọc?**
   - API từ chối ở bước kiểm tra lược đồ với **`400 Bad Request`** (hoặc `errors` chuẩn GraphQL) và không thực thi resolver.
   - Không trả hết để client tự lọc vì: (1) vẫn gây **over-fetching** làm lãng phí băng thông/pin thiết bị, (2) không kiểm soát được quyền truy cập dữ liệu (rò rỉ trường nhạy cảm trong bộ nhớ/CSDL), và (3) vẫn phát sinh chi phí tính toán thừa ở máy chủ.
6. **Ứng dụng di động 12 màn hình, mỗi màn hình cần 3–5 tài nguyên, băng thông hạn chế: chọn công nghệ nào, vì sao?**
   - Chọn **GraphQL**: (1) Giảm thiểu tối đa **round-trip** trên mạng di động độ trễ cao (gộp 3–5 tài nguyên vào 1 truy vấn), (2) loại bỏ **over-fetching** nhờ chọn đúng trường cần hiển thị, tiết kiệm dung lượng dữ liệu và pin, (3) 12 màn hình tự chủ thay đổi giao diện qua một URL `/graphql` duy nhất mà không làm **phình điểm cuối** API.
7. **Đề xuất 3 chiến lược bảo vệ máy chủ GraphQL khỏi truy vấn quá sâu, quá nặng:**
   1. **Giới hạn độ sâu truy vấn (Query Depth Limiting):** Từ chối các truy vấn lồng quá số tầng quy định (ví dụ tối đa độ sâu 4–5 cấp).
   2. **Tính và giới hạn độ phức tạp (Query Complexity / Cost Analysis):** Gán trọng số cho mỗi trường/danh sách phân trang; nếu tổng điểm chi phí vượt ngưỡng cho phép sẽ chặn trước khi chạy resolver.
   3. **Giới hạn thời gian thực thi & kích thước (Timeout / Rate Limiting / Persisted Queries):** Cắt yêu cầu vượt quá thời gian xử lý tối đa, áp dụng phân trang bắt buộc (`first/limit`), và sử dụng *Persisted Queries* trong môi trường production.

---

## 7. Hướng dẫn khởi chạy và kiểm thử

### 7.1. Chạy `BookGraphql` (Phần 2 — Cổng `5200`)
```powershell
cd BookGraphql
dotnet build BookGraphql.slnx

# Terminal 1 - Chạy máy chủ
dotnet run --project src/BookGraphql.Api --urls http://localhost:5200

# Terminal 2 - Chạy máy khách
dotnet run --project src/BookGraphql.Client -- http://localhost:5200
```
Mở [`BookGraphql/requests.http`](BookGraphql/requests.http) bằng REST Client trong VS Code để gửi từng ca kiểm thử.

### 7.2. Chạy `GraphqlSubmissionSystem` (Phần 3 — Cổng `5000`)
```powershell
cd GraphqlSubmissionSystem
dotnet build GraphqlSubmissionSystem.slnx

# Terminal 1 - Chạy máy chủ
dotnet run --project src/Submission.GraphqlApi --urls http://localhost:5000

# Terminal 2 - Chạy máy khách (2 màn hình + BT1 maxPoints + So sánh byte + Benchmark BT3)
dotnet run --project src/Submission.GraphqlClient -- http://localhost:5000
```
Mở [`GraphqlSubmissionSystem/requests.http`](GraphqlSubmissionSystem/requests.http) để chạy đầy đủ 13 ca kiểm thử HTTP và các ca phá thử.
