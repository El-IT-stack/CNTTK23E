# BÁO CÁO BÀI TẬP THỰC HÀNH 4: CÁC KIỂU API PHÍA MÁY KHÁCH — REST VÀ GRAPHQL

**Học phần:** Phát triển ứng dụng phân tán  
**Hệ thống:** `BookGraphql` (Luyện kỹ thuật Phần 2) & `GraphqlSubmissionSystem` — EduSubmit GraphQL (Thực hành Phần 3 + BT1, BT2, BT3, BT4)  
**Tiêu đề nộp PR:** `Bai4 - DTC241200006 - Lý Thị Hà`

---

## 1. Cấu trúc thư mục `Bai4` và Hướng dẫn chạy

```text
Bai4/
├─ README.md                                  # Báo cáo thiết kế, giải thích, phá thử và trả lời câu hỏi Bài 4
├─ BookGraphql/                               # Phần 2: Ví dụ luyện kỹ thuật GraphQL (cổng 5200)
│  ├─ BookGraphql.slnx
│  ├─ .gitignore
│  ├─ requests.http                           # 9 ca kiểm thử REST Client
│  └─ src/
│     ├─ BookGraphql.Api/Program.cs
│     └─ BookGraphql.Client/Program.cs
└─ GraphqlSubmissionSystem/                   # Phần 3: Áp dụng vào EduSubmit + BT1, BT2, BT3 (cổng 5000)
   ├─ GraphqlSubmissionSystem.slnx
   ├─ .gitignore
   ├─ requests.http                           # 14 ca kiểm thử REST Client
   └─ src/
      ├─ Submission.GraphqlApi/
      │  ├─ Program.cs                        # Dữ liệu mẫu (+ MaxPoints), GET /, GET /api/assignments, POST /graphql
      │  └─ SimpleGraphqlExecutor.cs          # Phân tích truy vấn, kiểm tra lược đồ, resolver (gồm maxPoints & lồng submissions)
      └─ Submission.GraphqlClient/Program.cs  # Gửi 5 truy vấn + Bước 7 đo byte + BT3 đo hiệu năng 10 lần
```

### Cách biên dịch và chạy

**A. Chạy `BookGraphql` (cổng 5200):**
```powershell
cd BookGraphql
dotnet build BookGraphql.slnx

# Terminal 1 - Máy chủ API
dotnet run --project src/BookGraphql.Api --urls http://localhost:5200

# Terminal 2 - Máy khách Console
dotnet run --project src/BookGraphql.Client -- http://localhost:5200
```

**B. Chạy `GraphqlSubmissionSystem` (cổng 5000):**
```powershell
cd GraphqlSubmissionSystem
dotnet build GraphqlSubmissionSystem.slnx

# Terminal 1 - Máy chủ API
dotnet run --project src/Submission.GraphqlApi --urls http://localhost:5000

# Terminal 2 - Máy khách Console
dotnet run --project src/Submission.GraphqlClient -- http://localhost:5000
```
*(Lưu ý: Mở tệp `requests.http` trong VS Code với tiện ích REST Client để chạy trực tiếp từng ca kiểm thử.)*

---

## 2. Trả lời 3 câu hỏi đặt vấn đề đầu giờ 

1. **Cùng một danh sách bài tập, điện thoại cần 2 trường, trang giảng viên cần 5 trường. Một API có phục vụ được cả hai mà không thừa, không thiếu?**
   - **Được**, nếu sử dụng **GraphQL** để máy khách tự mô tả danh sách trường cần lấy trong nội dung truy vấn gửi đến cùng một điểm cuối `POST /graphql`. Màn hình điện thoại chỉ hỏi `{ assignments { id title } }`, trang giảng viên hỏi `{ assignments { id title dueDate isOpen submissionCount } }` — cùng một URL nhưng trả về đúng 2 hình dạng JSON khác nhau, không thừa và không thiếu.

2. **Màn hình chi tiết lượt nộp cần dữ liệu từ 4 tài nguyên (Bài tập, Sinh viên, Lượt nộp, Điểm). Phải gọi máy chủ mấy lần?**
   - Với **REST thuần**: Phải gọi **4 lần** (`GET /api/assignments/2`, `GET /api/users/SV001`, `GET /api/submissions/{id}`, `GET /api/submissions/{id}/result`). Nếu mỗi lượt mất ~100 ms và gọi tuần tự thì tổng thời gian chờ là **~400 ms** (đây là hạn chế **under-fetching**).
   - Với **GraphQL**: Chỉ cần **1 lượt đi–về (~100 ms)** bằng một truy vấn lồng các quan hệ, máy chủ tự ghép dữ liệu rồi trả về trong một phản hồi JSON duy nhất.

3. **Đã có REST rồi, khi nào mới đáng thêm GraphQL? Có nên bỏ REST không?**
   - **Khi nào nên thêm GraphQL:** Khi hệ thống có nhiều màn hình/loại máy khách (web, iOS, Android, bảng điều khiển tổng hợp), mỗi màn hình cần tổ hợp dữ liệu lồng nhau khác nhau hoặc hoạt động trên mạng di động băng thông hạn chế.
   - **Có nên bỏ REST không:** **Không.** GraphQL không thay thế hoàn toàn REST mà bổ sung cho REST. Nên giữ REST cho các thao tác cốt lõi, tài nguyên ranh giới rõ, cần bộ nhớ đệm HTTP/CDN (hoặc tải tệp `multipart/form-data`), và dùng GraphQL cho các màn hình đọc tổng hợp linh hoạt.

---

## 3. Thiết kế GraphQL cho EduSubmit — 5 câu hỏi thiết kế

| # | Câu hỏi thiết kế | Câu trả lời áp dụng cho EduSubmit (`GraphqlSubmissionSystem`) |
| :-: | :--- | :--- |
| **①** | **Màn hình cần trường nào?** | - **Danh sách bài tập (Sinh viên):** `id`, `title`, `isOpen`.<br>- **Bảng điều khiển (Giảng viên):** `id`, `title`, `dueDate`, `submissionCount`.<br>- **Mở rộng BT1 (Xem thang điểm):** `id`, `title`, `maxPoints`.<br>- **Mở rộng BT2 (Xem chi tiết lượt nộp):** `id`, `title`, `submissions { studentCode status }`. |
| **②** | **Kiểu và quan hệ là gì?** | Kiểu `Assignment` gồm `id`, `title`, `description`, `dueDate`, `isOpen`, `maxPoints`, `submissionCount`, và quan hệ 1–nhiều với danh sách `submissions: [Submission!]!`. Kiểu `Submission` gồm `studentCode`, `status`. |
| **③** | **Điểm vào ở đâu?** | Một điểm cuối duy nhất `POST /graphql` với trường gốc đọc `Query.assignments` (không tham số trong bản tối giản; ngoài ra giữ `GET /api/assignments` kiểu REST để so sánh kích thước payload và đo hiệu năng). |
| **④** | **Resolver lấy dữ liệu từ đâu?** | - **Đọc thẳng thuộc tính:** `id`, `title`, `description`, `isOpen`, `maxPoints`.<br>- **Định dạng dữ liệu:** `dueDate` chuyển từ `DateOnly` sang chuỗi `"yyyy-MM-dd"` khớp kiểu `String`.<br>- **Trường tính ra:** `submissionCount` = `assignment.Submissions.Count` (máy khách không cần tải cả danh sách lượt nộp về để tự đếm).<br>- **Quan hệ lồng (BT2):** `submissions` gọi tiếp bộ phân giải con `ShapeSubmission` cho từng phần tử. |
| **⑤** | **Lỗi và giới hạn?** | Kiểm tra theo các nấc: truy vấn rỗng, lỗi cú pháp thiếu dấu ngoặc `}`, sai dạng `assignments { ... }`, trường không nằm trong `SupportedAssignmentFields` / `SupportedSubmissionFields` (phân biệt hoa thường `Ordinal`), hoặc chọn sai trường con → trả `HTTP 400 Bad Request` kèm `{ "data": null, "errors": [...] }`. Hợp lệ → trả `HTTP 200 OK` kèm `{ "data": { "assignments": [...] }, "errors": null }`. |

**Lược đồ SDL tương ứng của `GraphqlSubmissionSystem`:**
```graphql
type Assignment {
  id: ID!
  title: String!
  description: String
  dueDate: String!
  isOpen: Boolean!
  maxPoints: Int!
  submissionCount: Int!
  submissions: [Submission!]!
}

type Submission {
  studentCode: String!
  status: String!
}

type Query {
  assignments: [Assignment!]!
}
```

---

## 4. Giải thích kỹ thuật trọng tâm 

### 4.1. Vì sao ở máy chủ dùng `Dictionary<string, object?>` và ở máy khách dùng `JsonElement?`?
- **Phía máy chủ — `Dictionary<string, object?>` (trong `ShapeBook` / `ShapeAssignment`):**
  - Trong C#, nếu trả về một `record` hay `class` cố định (như `Assignment`), trình tuần tự hóa `System.Text.Json` sẽ xuất **tất cả** thuộc tính của lớp đó (kể cả gán `null` thì khóa vẫn xuất hiện trong JSON).
  - Dùng `Dictionary<string, object?>` cho phép **chỉ thêm đúng những khóa (key) mà máy khách đã yêu cầu** trong truy vấn. Các trường không được hỏi hoàn toàn không tồn tại trong từ điển nên không xuất hiện trong JSON trả về — hiện thực hóa đúng bản chất *"hình dạng JSON trả về = hình dạng truy vấn"*.
- **Phía máy khách — `JsonElement?` (trong `GraphqlResponse`):**
  - Vì mỗi truy vấn GraphQL có thể yêu cầu một tập trường hoàn toàn khác nhau (truy vấn gọn 3 trường, bảng điều khiển 4 trường, truy vấn lồng thêm mảng `submissions`,...), dữ liệu trong `data` **không có cấu trúc tĩnh cố định**.
  - Nếu ép deserialize vào một lớp DTO C# cố định, ta phải tạo hàng loạt lớp DTO riêng cho từng truy vấn. `JsonElement?` của `System.Text.Json` cho phép đọc, duyệt và định dạng lại bất kỳ cây JSON linh hoạt nào mà không cần khai báo trước DTO cố định.

### 4.2. So sánh REST và GraphQL trên 7 tiêu chí 

| Tiêu chí | REST | GraphQL |
| :--- | :--- | :--- |
| **Điểm cuối** | Nhiều URL, mỗi URL gắn với một tài nguyên | Một điểm cuối duy nhất (`POST /graphql`) |
| **Hình dạng dữ liệu** | Máy chủ quyết định cố định theo từng URL | Máy khách tự chỉ định danh sách trường trong truy vấn |
| **Quan hệ tài nguyên** | Gọi nhiều điểm cuối hoặc dùng tham số `?include=` | Lồng trực tiếp các quan hệ trong cùng một truy vấn |
| **Phiên bản API** | Dùng `/v1/`, `/v2/` hoặc header phiên bản | Tiến hóa lược đồ: thêm trường mới, đánh dấu `@deprecated` trường cũ |
| **Bộ nhớ đệm HTTP** | Tận dụng trực tiếp `ETag`, `Cache-Control`, proxy, CDN | Chủ yếu dùng `POST`, cần đệm ở phía máy khách (Apollo, Relay) |
| **Công cụ kiểm thử** | `curl`, `.http`, Postman, Swagger/OpenAPI | GraphiQL, Nitro, Apollo Studio, `.http` |
| **Đường cong học tập** | Thấp, quen thuộc với HTTP/Web cơ bản | Cao hơn: cần nắm SDL, cú pháp truy vấn, resolver, DataLoader |

- **2 tiêu chí REST thắng (ví dụ EduSubmit):**
  1. *Bộ nhớ đệm HTTP:* Danh sách đề bài hoặc thông tin môn học ít thay đổi có thể cache qua `GET /api/assignments` bằng `ETag`/CDN.
  2. *Đường cong học tập & đơn giản cho thao tác cố định:* Nộp tệp bài làm (`POST /api/assignments/{id}/submissions`) có hợp đồng cố định, mã trạng thái HTTP rõ ràng (`201 Created`, `409 Conflict`).
- **2 tiêu chí GraphQL thắng (ví dụ EduSubmit):**
  1. *Hình dạng dữ liệu linh hoạt:* Cùng `/graphql`, điện thoại sinh viên chỉ tải `id, title, isOpen` (tiết kiệm >70% dung lượng), bảng điều khiển giảng viên lấy `id, title, dueDate, submissionCount`.
  2. *Quan hệ tài nguyên:* Màn hình chi tiết lấy `assignments` kèm danh sách `submissions` chỉ trong 1 lượt gọi thay vì gọi nhiều URL.

### 4.3. Chọn REST hay GraphQL cho EduSubmit?
EduSubmit **kết hợp cả ba cơ chế** trong cùng một ứng dụng ASP.NET Core, đặt đúng công nghệ vào đúng vai trò:
- **REST (`/api/...`):** Cho các thao tác cốt lõi (tạo bài tập, nộp bài, upload tệp, đọc một tài nguyên đơn lẻ) vì ranh giới tài nguyên rõ ràng, hợp đồng đơn giản, tận dụng mã trạng thái HTTP và bộ nhớ đệm.
- **GraphQL (`POST /graphql`):** Cho các màn hình đọc tổng hợp nhiều dữ liệu (bảng điều khiển giảng viên, danh sách bài tập tối ưu băng thông cho ứng dụng di động sinh viên) để tránh over-fetching, under-fetching và phình điểm cuối.
- **SignalR (`/hubs/submissions`):** Cho thông báo đẩy thời gian thực khi trạng thái chấm bài thay đổi (`received` → `processing` → `graded`).

### 4.4. Hai điểm khác biệt chính giữa `BookGraphql` và `EduSubmit GraphQL` 
1. **Tổ chức mã nguồn:** `BookGraphql` đặt toàn bộ hàm xử lý (`ExecuteQuery`, `ParseBookFields`, `ShapeBook`) dạng `static` ngay trong `Program.cs`; còn `EduSubmit GraphQL` tách thành lớp riêng `SimpleGraphqlExecutor.cs` khởi tạo một lần để tái sử dụng và dễ mở rộng.
2. **Trường tính ra và quan hệ dữ liệu:** `BookGraphql` chỉ đọc thẳng 5 thuộc tính phẳng của `Book`; còn `EduSubmit GraphQL` có trường tính toán động `submissionCount` (`Submissions.Count`), định dạng `DateOnly`, danh sách lồng `submissions` và thêm điểm cuối REST `GET /api/assignments` để so sánh kích thước dữ liệu.

---

## 5. Kết quả chạy thực tế & Đo hiệu năng 

### 5.1. Kết quả chạy `BookGraphql` (3 truy vấn trên cùng `POST /graphql`)
- **Truy vấn rút gọn (`id, title`):** Trả `200 OK`, mỗi phần tử trong `books` chỉ gồm 2 khóa `id` và `title` (5 cuốn sách).
- **Truy vấn đầy đủ (`id, title, author, year, genre`):** Trả `200 OK`, mỗi phần tử có đủ 5 khóa.
- **Truy vấn lỗi (`id, price`):** Trả `400 Bad Request`:
  ```text
  Loi 400: Truong khong ho tro: price. Cac truong ho tro: id, title, author, year, genre
  ```

### 5.2. Kết quả chạy `GraphqlSubmissionSystem` (5 truy vấn trên cùng `POST /graphql`)
1. **Màn hình danh sách sinh viên (`id, title, isOpen`):** `200 OK` — 3 bài tập, mỗi bài chỉ có 3 khóa.
2. **Bảng điều khiển giảng viên (`id, title, dueDate, submissionCount`):** `200 OK` — trả `dueDate` định dạng `yyyy-MM-dd` và trường tính ra `submissionCount` (`2`, `1`, `0`).
3. **BT1 — Trường mở rộng `maxPoints` (`id, title, maxPoints`):** `200 OK` — trả `maxPoints` lần lượt là `10`, `10`, `15`.
4. **BT2 — Truy vấn lồng (`id, title, submissions { studentCode status }`):** `200 OK` — trả cấu trúc JSON lồng đúng từng lượt nộp của mỗi bài tập (`SV001/received`, `SV002/graded`, `SV001/processing`, `[]`).
5. **Truy vấn lỗi (`id, score`):** `400 Bad Request` — in `Loi 400: Truong khong ho tro: score.` và máy khách không bị sập.

### 5.3. Bước 7 — So sánh kích thước phản hồi 1 lần gọi (đo thực tế)

| Cơ chế | Yêu cầu | Kích thước phản hồi | Ghi chú |
| :--- | :--- | :---: | :--- |
| **REST** | `GET /api/assignments` | **641 byte** | Trả toàn bộ 7 trường kèm mảng `submissions` (over-fetching) |
| **GraphQL** | `POST /graphql` (`id, title, isOpen`) | **189 byte** | Chỉ trả đúng 3 trường màn hình danh sách cần |
| **Tiết kiệm** | — | **Giảm 70.5%** | Chênh lệch còn lớn hơn nhiều khi số bài tập và số lượt nộp tăng lên |

### 5.4. BT3 — Đo hiệu năng 10 lần liên tiếp REST vs GraphQL (`id, title`)

| Cơ chế (10 lần gọi liên tiếp trên `localhost`) | Tổng dung lượng nhận | Tổng thời gian | Tỷ lệ dung lượng |
| :--- | :---: | :---: | :---: |
| **REST** `GET /api/assignments` | **6 410 byte** | **2.13 ms** | 1× (gốc) |
| **GraphQL** `POST /graphql` (`id, title`) | **1 460 byte** | **2.95 ms** | **Nhẹ hơn ~4.39 lần** |

**Giải thích kết quả:**
- **Về dung lượng (byte):** GraphQL giảm gần **4,4 lần** lượng dữ liệu truyền qua mạng vì loại bỏ hoàn toàn `description`, `dueDate`, `isOpen`, `maxPoints` và mảng `submissions`.
- **Về thời gian trên `localhost`:** Thời gian chênh lệch rất nhỏ, thậm chí GraphQL chậm hơn khoảng `0.8 ms` vì máy chủ phải tốn thêm chi phí CPU để đọc thân yêu cầu `POST`, phân tích cú pháp truy vấn và kiểm tra trường, trong khi trên cùng máy (`localhost`) độ trễ mạng gần như bằng 0.
- **Trên mạng thực tế (4G/5G/di động):** Khi băng thông hạn chế và độ trễ cao, việc giảm ~4,4 lần số byte truyền tải (và giảm số lượt đi–về) sẽ giúp GraphQL nhanh hơn và tiết kiệm pin/dữ liệu di động rõ rệt so với REST.

---

## 6. Bảng Phá thử / Thí nghiệm 

### 6.1. Phá thử `BookGraphql` 

| STT | Thao tác | Dự đoán | Kết quả thật (đã chạy) | Giải thích |
| :-: | :--- | :--- | :--- | :--- |
| 1 | `POST /graphql` với `{ books { Title } }` | Lỗi 400 vì viết hoa `Title` | `HTTP 400` — `"Truong khong ho tro: Title..."` | So sánh tên trường dùng `StringComparer.Ordinal` nên phân biệt hoa thường. |
| 2 | `POST /graphql` với `{ book(id: 3) { title } }` | Lỗi 400 do không khớp mẫu `books { ... }` | `HTTP 400` — `"Truy van can co dang: query { books { id title } }."` | Bộ phân tích tối giản dùng Regex chưa hỗ trợ trường gốc `book` và `argument`. |
| 3 | `POST /graphql` với `{ "query": "" }` | Lỗi 400 báo truy vấn rỗng | `HTTP 400` — `"Truy van GraphQL khong duoc rong."` | Bị chặn ngay ở nấc kiểm tra 1 (`IsNullOrWhiteSpace`). |
| 4 | Gửi `GET /graphql` | Lỗi 405 vì chỉ hỗ trợ `POST` | `HTTP 405 Method Not Allowed` | Máy chủ chỉ ánh xạ `app.MapPost("/graphql", ...)`. |
| 5 | `POST /graphql` bỏ header `Content-Type` | Lỗi 415 không hỗ trợ kiểu nội dung | `HTTP 415 Unsupported Media Type` | Model binding của ASP.NET Core yêu cầu `Content-Type: application/json`. |
| 6 | Tắt máy chủ rồi chạy `BookGraphql.Client` | Client báo lỗi kết nối mạng, không sập | In `Loi mang (khong ket noi duoc toi http://localhost:5200/): No connection could be made...` | Hai tiến trình phân tán độc lập; khối `try/catch (HttpRequestException)` giúp client xử lý an toàn. |

### 6.2. Phá thử `GraphqlSubmissionSystem` 

| STT | Thao tác | Dự đoán | Kết quả thật (đã chạy) | Giải thích |
| :-: | :--- | :--- | :--- | :--- |
| 1 | `{ assignments { Title } }` | `400 Bad Request` | `HTTP 400` — `"Truong khong ho tro: Title."` | Kiểm tra theo `StringComparer.Ordinal`, phân biệt chữ hoa và chữ thường. |
| 2 | `{ assignment(id: 1) { title } }` | `400 Bad Request` | `HTTP 400` — `"Truy van can co dang: query { assignments { id title } }."` | Bản tối giản chỉ có điểm vào `assignments`, chưa cài `argument`. |
| 3 | `{ assignments { id id title } }` | `200 OK`, mỗi phần tử chỉ có 1 khóa `id` | `HTTP 200` — mỗi bài tập chỉ gồm `id` và `title` (không lặp) | Tập `HashSet<string>` (`seen.Add`) loại bỏ trường bị hỏi trùng. |
| 4 | `{ assignments { title submissions { score } } }` | `400 Bad Request` báo lỗi trường con `score` | `HTTP 400` — `"Truong khong ho tro trong submissions: score."` | Bộ kiểm tra đối chiếu đệ quy các trường con với `SupportedSubmissionFields` (`studentCode`, `status`). |
| 5 | `{ assignments { id }` (thiếu dấu `}`) | `400 Bad Request` lỗi cú pháp | `HTTP 400` — `"Loi cu phap: Truy van ket thuc dot ngot (dau '{' va '}' khong khop)."` | Bộ thực thi kiểm tra cân bằng ngoặc trước khi phân giải. |
| 6 | `{ "query": "" }` | `400 Bad Request` | `HTTP 400` — `"Truy van GraphQL khong duoc rong."` | Bị chặn ở nấc 1 của `Execute`. |
| 7 | `POST /graphql` thiếu `Content-Type` | `415 Unsupported Media Type` | `HTTP 415 Unsupported Media Type` | Minimal API bắt buộc header `application/json` để bind JSON. |
| 8 | `GET /graphql?query={assignments{id}}` | `405 Method Not Allowed` | `HTTP 405 Method Not Allowed` | Chỉ ánh xạ phương thức `POST` cho `/graphql`. |
| 9 | Thân JSON sai khóa `{ "q": "{ assignments { id } }" }` | `400 Bad Request` báo rỗng | `HTTP 400` — `"Truy van GraphQL khong duoc rong."` | Sai tên khóa JSON nên thuộc tính `request.Query` là `null`, bị chặn ở nấc 1. |

---

## 7. Bài tập 4 — Thiết kế lược đồ GraphQL (SDL) 

### Lược đồ SDL
```graphql
type Assignment {
  id: ID!
  title: String!
  dueDate: String!
  isOpen: Boolean!
  submissionCount: Int!       # Tổng số lượt nộp
  gradedRate: Float!          # Tỉ lệ bài đã chấm (0.0 .. 1.0)
  lateStudents: [Student!]!   # Danh sách sinh viên trễ hạn
}

type Student {
  code: String!
  fullName: String!
  email: String
}

type Query {
  dashboard(courseId: ID!): [Assignment!]!
}
```

### Truy vấn mẫu từ màn hình Bảng điều khiển
```graphql
query BangDieuKhien($courseId: ID!) {
  dashboard(courseId: $courseId) {
    id
    title
    dueDate
    submissionCount
    gradedRate
    lateStudents {
      code
      fullName
    }
  }
}
```
Với phần biến gửi kèm:
```json
{
  "courseId": "PTUDPT"
}
```
**Giải thích cách dùng:** Thay vì phải gọi nhiều endpoint REST (lấy danh sách bài tập → đếm lượt nộp từng bài → tính tỉ lệ đã chấm → tra cứu danh sách sinh viên trễ hạn), màn hình bảng điều khiển chỉ gửi **1 truy vấn duy nhất** dùng biến `$courseId`. Các trường tổng hợp (`submissionCount`, `gradedRate`) và danh sách lồng (`lateStudents`) được máy chủ tính toán/ghép trong bộ phân giải và trả về đúng một JSON gọn nhẹ.

---

## 8. Trả lời các câu hỏi kiểm tra & luyện tập trong bài giảng

### 8.1. Phân biệt `[String]!` và `[String!]` trong SDL 
- **`[String]!`**: Danh sách **không được `null`** (phải là mảng, có thể là mảng rỗng `[]`), nhưng **các phần tử bên trong có thể `null`** (ví dụ: `["a", null, "b"]` hợp lệ, còn `null` không hợp lệ).
- **`[String!]`**: Bản thân danh sách **có thể `null`**, nhưng nếu danh sách tồn tại thì **mọi phần tử bên trong đều không được `null`** (ví dụ: `null` hoặc `["a", "b"]` hợp lệ, còn `["a", null]` không hợp lệ).

### 8.2. Năm bước đường đi của truy vấn GraphQL 
1. **Nhận:** Máy chủ tiếp nhận `POST /graphql` với thân JSON `{ "query": ... }`.
2. **Phân tích cú pháp (Parse):** Chuyển văn bản truy vấn thành cây cú pháp chứa danh sách trường cần lấy.
3. **Kiểm tra (Validate):** Đối chiếu truy vấn với lược đồ (tên trường, kiểu dữ liệu, tham số). Nếu sai, dừng ngay và trả về `errors` trước khi chạm dữ liệu.
4. **Thực thi (Execute):** Gọi bộ phân giải (resolver) cho từng trường để lấy hoặc tính toán giá trị. *(Bước này tương ứng với **"đầu bếp nấu từng món"** trong ví dụ quán ăn.)*
5. **Trả về:** Gom kết quả thành phản hồi JSON `{ "data": ... }` hoặc `{ "errors": ... }`.

### 8.3. Thử thách chọn REST hay GraphQL cho 4 tình huống
- **A. API công khai cho đối tác tra cứu danh sách môn học → Chọn REST:** Bên thứ ba cần hợp đồng cố định, dễ viết tài liệu, dữ liệu ít thay đổi và tận dụng tốt cache HTTP/CDN.
- **B. Ứng dụng di động sinh viên (12 màn hình, mỗi màn hình ghép 3–5 tài nguyên) → Chọn GraphQL:** Giảm mạnh over-fetching và under-fetching, tiết kiệm băng thông di động và giảm số lượt đi–về.
- **C. Dịch vụ nhận tệp bài nộp (file `.zip` 20 MB) → Chọn REST:** Tải tệp là thao tác ghi nhị phân cố định (`POST multipart/form-data`), không có nhu cầu "chọn trường".
- **D. Bảng điều khiển giảng viên (lượt nộp, tỉ lệ chấm, sinh viên trễ hạn) → Chọn GraphQL:** Màn hình tổng hợp nhiều nguồn dữ liệu liên quan và thường xuyên thay đổi yêu cầu hiển thị.

### 8.4. Luyện tập PI 4.2 — Viết 3 truy vấn cho `BookGraphql` mở rộng
- **A (Màn hình "Kệ sách Web" — dùng argument):**
  ```graphql
  query {
    books(genre: "Web") {
      title
    }
  }
  ```
- **B (Màn hình chi tiết theo `id` người dùng nhập — dùng variable):**
  ```graphql
  query ChiTiet($id: ID!) {
    book(id: $id) {
      title
      author
      year
    }
  }
  ```
  *(Biến JSON gửi kèm: `{ "variables": { "id": "3" } }`)*
- **C (Nút "Thêm sách" — dùng mutation):**
  ```graphql
  mutation {
    addBook(title: "Clean Architecture", author: "Robert C. Martin") {
      id
      title
    }
  }
  ```

---

## 9. Trả lời 7 câu hỏi ôn tập và thảo luận cuối chương 

### Câu 1: Cho ví dụ over-fetching và under-fetching trong API quản lý bài tập; nêu rõ cần gì, nhận gì.
- **Over-fetching (Truy xuất thừa):** Màn hình danh sách bài tập trên điện thoại **chỉ cần** 3 trường `id`, `title`, `isOpen`, nhưng khi gọi `GET /api/assignments` kiểu REST, máy chủ **trả về** toàn bộ 7 trường gồm cả `description`, `dueDate`, `maxPoints` và nguyên mảng `submissions` (thực đo `641 byte` thay vì `189 byte` — thừa >70% dữ liệu rồi phải bỏ đi).
- **Under-fetching (Truy xuất thiếu):** Màn hình chi tiết một lượt nộp **cần** tiêu đề bài tập, tên sinh viên, trạng thái nộp và điểm số; nhưng gọi `GET /api/submissions/{id}` **chỉ nhận** được trạng thái và mã liên kết (`assignmentId`, `studentCode`). Máy khách buộc phải gọi thêm 3 yêu cầu REST nữa (`assignments`, `users`, `result`) mới đủ dữ liệu hiển thị.

### Câu 2: Vẽ sơ đồ và giải thích vai trò lược đồ, truy vấn, bộ phân giải trong một yêu cầu.

```mermaid
flowchart LR
    C[Máy khách] -->|"1. Gửi POST /graphql<br/>{ query }"| E[Điểm cuối /graphql]
    E -->|"2. Phân tích cú pháp"| P[Parser]
    P -->|"3. Đối chiếu hợp đồng"| S["Lược đồ (Schema / SDL)"]
    S -->|"Sai trường/kiểu"| Err["400 { data: null, errors }"]
    S -->|"Hợp lệ"| R["4. Bộ phân giải (Resolver)"]
    R -->|"Đọc bộ nhớ / CSDL / tính toán"| D[(Kho dữ liệu)]
    R -->|"5. Gom JSON đúng hình dạng"| Ok["200 { data: {...} }"]
```

- **Lược đồ (Schema):** Đóng vai trò là *bản hợp đồng kiểu chặt* giữa máy chủ và máy khách, khai báo rõ hệ thống có những kiểu dữ liệu nào, trường nào, kiểu gì và điểm vào (`Query`, `Mutation`) nào được phép hỏi. Giúp phát hiện và từ chối truy vấn sai trước khi chạy.
- **Truy vấn (Query):** Là *văn bản yêu cầu* máy khách gửi lên để mô tả chính xác các trường và cấu trúc lồng mình muốn nhận.
- **Bộ phân giải (Resolver):** Là *các hàm thực thi phía máy chủ* ứng với từng trường, chịu trách nhiệm lấy dữ liệu từ bộ nhớ/CSDL/dịch vụ khác hoặc tính toán ra giá trị (như `submissionCount`) rồi ghép vào JSON kết quả.

### Câu 3: Giải thích `!` và `[Type!]!` trong SDL, cho ví dụ.
- Dấu **`!`** (Non-null): Cam kết giá trị đó **bắt buộc có và không bao giờ `null`** (nếu ở tham số thì máy khách bắt buộc phải truyền; nếu ở trường trả về thì máy chủ cam kết không trả `null`).
- **`[Type!]!`**: Nghĩa là **danh sách không bao giờ `null`** (dấu `!` ngoài cùng — có thể là danh sách rỗng `[]`) **và mọi phần tử bên trong danh sách đều không được `null`** (dấu `!` bên trong).
- *Ví dụ:* `assignments: [Assignment!]!` đảm bảo khi truy vấn `assignments`, máy khách luôn nhận một mảng JSON (kể cả `[]`), và mỗi phần tử trong mảng chắc chắn là một đối tượng `Assignment` hợp lệ chứ không có phần tử `null`.

### Câu 4: Trình bày vấn đề N+1; khi nào xảy ra; giải quyết bằng gì.
- **Khái niệm & Khi nào xảy ra:** Xảy ra khi truy vấn một danh sách $N$ đối tượng cha kèm một trường quan hệ con phải truy vấn từ CSDL/dịch vụ khác. Ví dụ `{ assignments { title submissions { status } } }`: máy chủ chạy **1 truy vấn** lấy $N$ bài tập, sau đó resolver của `submissions` bị gọi lặp lại cho từng bài tập, phát sinh thêm **$N$ truy vấn riêng lẻ** vào CSDL → tổng cộng $N + 1$ truy vấn, làm chậm nghiêm trọng khi $N$ lớn.
- **Cách giải quyết:** Sử dụng **DataLoader** (cơ chế gom nhóm *batching* và đệm trong một lượt thực thi *caching*). DataLoader thu thập toàn bộ `AssignmentId` trong cùng một lượt thực thi rồi gộp lại thành **1 câu truy vấn duy nhất** (`WHERE AssignmentId IN (1, 2, ..., N)`), giảm từ $N + 1$ lượt xuống chỉ còn **2 lượt** gọi CSDL.

### Câu 5: Truy vấn có trường không hỗ trợ thì API trả gì? Vì sao không trả hết để máy khách tự lọc?
- **API trả về gì:** Trong `SimpleGraphqlExecutor`, API dừng ngay ở bước kiểm tra lược đồ và trả về mã **`400 Bad Request`** với thân JSON `{ "data": null, "errors": ["Truong khong ho tro: <tên_trường>."] }` (trong máy chủ GraphQL chuẩn, phản hồi chứa mảng `errors` nêu rõ `message`, `locations`, `path`).
- **Vì sao không trả hết rồi để máy khách tự lọc:**
  1. **Mất lợi ích tiết kiệm băng thông:** Gây ra chính lỗi *over-fetching* mà GraphQL sinh ra để giải quyết.
  2. **Nguy cơ rò rỉ dữ liệu & bảo mật:** Máy khách không được phép tự ý đọc các trường nội bộ/nhạy cảm không có trong hợp đồng lược đồ.
  3. **Che giấu lỗi lập trình:** Nếu gõ nhầm tên trường (ví dụ `Title` thay vì `title`, `score` thay vì `maxPoints`), việc báo lỗi sớm ở bước kiểm tra giúp lập trình viên phát hiện bug ngay lập tức thay vì nhận `null` âm thầm.

### Câu 6: Ứng dụng di động 12 màn hình, mỗi màn hình 3–5 tài nguyên, băng thông hạn chế — chọn gì, vì sao?
- **Lựa chọn:** **GraphQL**.
- **Lý do:**
  1. **Tránh under-fetching:** Mỗi màn hình ghép 3–5 tài nguyên; nếu dùng REST sẽ tốn 3–5 lượt đi–về trên mạng di động độ trễ cao, làm ứng dụng tải chậm. GraphQL gom gọn thành **1 lượt đi–về** duy nhất.
  2. **Tránh over-fetching:** Băng thông di động hạn chế nên chỉ tải đúng các trường mà từng màn hình hiển thị giúp tiết kiệm dung lượng mạng và pin.
  3. **Tránh phình điểm cuối:** 12 màn hình với 12 tổ hợp dữ liệu khác nhau không buộc nhóm backend phải viết và bảo trì 12 endpoint REST tùy biến; nhóm mobile chủ động điều chỉnh truy vấn nhanh hơn.

### Câu 7: Đề xuất 3 chiến lược bảo vệ máy chủ GraphQL khỏi truy vấn quá sâu, quá nặng.
1. **Giới hạn độ sâu truy vấn (Query Depth Limiting):** Đặt ngưỡng độ sâu lồng tối đa (ví dụ tối đa 5 cấp) để chặn các truy vấn vòng lặp vô hạn kiểu `assignment -> submissions -> student -> submissions -> ...` ngay ở bước kiểm tra trước khi thực thi.
2. **Phân tích và giới hạn độ phức tạp / chi phí truy vấn (Query Complexity / Cost Analysis):** Gán trọng số chi phí cho từng trường (đặc biệt là trường danh sách nhân theo `limit`), tính tổng chi phí trước khi chạy và từ chối nếu vượt ngưỡng cho phép.
3. **Bắt buộc phân trang (Pagination) kết hợp Giới hạn thời gian thực thi (Timeout) và Truy vấn đăng ký sẵn (Persisted Queries):** Ép giới hạn kích thước trang (`first`/`limit` tối đa, ví dụ 50 bản ghi), ngắt truy vấn nếu chạy quá timeout (ví dụ 5 giây), và trên hệ thống sản xuất chỉ cho phép thực thi danh sách truy vấn đã được duyệt trước (*Allow-list / Persisted Queries*) kèm Rate Limiting.
