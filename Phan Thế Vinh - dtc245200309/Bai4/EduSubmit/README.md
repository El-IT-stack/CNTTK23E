# EduSubmit GraphQL (.NET 10)

Hệ thống minh họa cơ chế GraphQL tự cài đặt bằng **ASP.NET Core Minimal API** và **Regex** (không sử dụng thư viện GraphQL bên ngoài), kèm **Console Client** đo và so sánh dung lượng phản hồi giữa REST và GraphQL.

## Cấu trúc thư mục

- `GraphqlSubmissionSystem.slnx`: Solution tổng hợp 2 project.
- `src/Submission.GraphqlApi/`: Minimal API chạy tại `http://localhost:5000`.
  - `Program.cs`: Định nghĩa model `Assignment`, `Submission`, `GraphqlRequest`, dữ liệu mẫu (3 bài tập) và các endpoint `GET /`, `GET /api/assignments`, `POST /graphql`.
  - `SimpleGraphqlExecutor.cs`: Bộ phân tích và thực thi truy vấn GraphQL theo 3 nấc kiểm tra và định hình dữ liệu trả về.
- `src/Submission.GraphqlClient/`: Console client gửi 3 truy vấn mẫu và đo byte REST vs GraphQL.
- `requests.http`: Tập 8 ca kiểm thử HTTP cho API.

## Hướng dẫn chạy

Mở 2 terminal tại thư mục `EduSubmit/`:

```bash
# Terminal 1: Chạy API server (http://localhost:5000)
dotnet run --project src/Submission.GraphqlApi

# Terminal 2: Chạy Console Client
dotnet run --project src/Submission.GraphqlClient
```

![Kết quả chạy](images/ket-qua-chay.png)

---

## Trả lời 3 câu hỏi đặt vấn đề

1. **Vì sao một endpoint `/graphql` duy nhất phục vụ được cả màn hình 2 trường và 5 trường?**
   Nhờ cơ chế chọn lọc trường (field selection) của GraphQL: máy khách chủ động khai báo chính xác danh sách trường cần dùng trong thân truy vấn gửi tới `POST /graphql`, và bộ thực thi trên server (`SimpleGraphqlExecutor` + `ShapeAssignment`) định hình đối tượng JSON trả về khớp đúng các trường đó. Không cần tạo thêm các endpoint REST riêng hay DTO cố định cho từng màn hình.

2. **Vì sao màn hình chi tiết lượt nộp tốn 4 lượt gọi với REST nhưng chỉ tốn 1 truy vấn với GraphQL?**
   Với REST phân rã theo tài nguyên, để hiển thị một màn hình tổng hợp chi tiết lượt nộp (bài tập, lượt nộp, thông tin sinh viên, trạng thái chấm điểm/nhận xét), client thường phải gọi tuần tự nhiều endpoint khác nhau (4 round-trip HTTP) dẫn đến tăng độ trễ và dữ liệu thừa. Với GraphQL, đồ thị kiểu (type graph) cho phép diễn đạt toàn bộ quan hệ lồng nhau trong một truy vấn lồng (nested query) duy nhất tới `/graphql` và nhận lại đúng dữ liệu cần thiết trong 1 lượt phản hồi.

3. **Vì sao không bỏ hẳn REST mà vẫn giữ kiến trúc song song REST + GraphQL?**
   Mỗi giao thức có thế mạnh riêng: **REST** phù hợp cho các thao tác cốt lõi đơn giản, tải toàn bộ tài nguyên chuẩn, tận dụng cơ chế HTTP caching (`GET`, `ETag`, CDN), webhook hoặc upload/download tệp bài nộp; trong khi **GraphQL** tối ưu cho các màn hình giao diện đa dạng và tổng hợp dữ liệu nhiều quan hệ để tránh over-fetching và giảm số lượt gọi mạng.

---

## 1. Thiết kế GraphQL (5 câu hỏi áp dụng cho EduSubmit)

### Câu 1: Màn hình cần trường nào?
- **Màn hình danh sách Sinh viên (SV):** Chỉ cần hiển thị tổng quan bài tập đang mở hay đã đóng để nộp bài -> cần `id`, `title`, `isOpen`. Không cần `description` dài dòng hay danh sách `submissions` của các sinh viên khác.
- **Bảng điều khiển Giảng viên (GV):** Cần theo dõi hạn nộp, số lượng bài đã nộp và thang điểm tối đa để chấm -> cần `id`, `title`, `dueDate`, `submissionCount`, `maxPoints`.
- **Màn hình chi tiết bài tập (mở rộng):** Cần đầy đủ `id`, `title`, `description`, `dueDate`, `isOpen`, `submissionCount`, `maxPoints`.

### Câu 2: Kiểu và quan hệ SDL (Schema Definition Language)
```graphql
type Submission {
  studentCode: String!
  status: String!
}

type Assignment {
  id: Int!
  title: String!
  description: String!
  dueDate: String!        # Định dạng yyyy-MM-dd
  isOpen: Boolean!
  maxPoints: Int!         # Thang điểm tối đa của bài tập
  submissionCount: Int!   # Trường tính toán động từ Submissions.Count
  submissions: [Submission!]!
}

type Query {
  assignments: [Assignment!]!
}
```
- Quan hệ dữ liệu: Một `Assignment` có quan hệ **1 - N** với `Submission` (`List<Submission>`).
- Trong phiên bản tối giản tự cài đặt bằng Regex, `Assignment` phơi bày 7 trường phẳng: `id`, `title`, `description`, `dueDate`, `isOpen`, `submissionCount`, `maxPoints`.

### Câu 3: Điểm vào Query (Entry Points)
- Điểm vào duy nhất hiện tại là `assignments` trong gốc `Query`: `{ assignments { ... } }`.
- Khi hệ thống phát triển có thể bổ sung thêm `assignment(id: Int!)` hoặc bộ lọc `assignments(isOpen: Boolean)` tại `Query`.

### Câu 4: Resolver lấy và tính dữ liệu từ đâu?
- Dữ liệu gốc lấy từ nguồn in-memory `List<Assignment>` được khởi tạo một lần trong `Program.cs` và truyền vào `SimpleGraphqlExecutor`.
- `ShapeAssignment` ánh xạ từng trường được yêu cầu:
  - Các trường trực tiếp (`id`, `title`, `description`, `isOpen`, `maxPoints`) lấy thẳng từ record `Assignment`.
  - `dueDate` được chuẩn hóa chuỗi theo định dạng ISO `"yyyy-MM-dd"`.
  - `submissionCount` là trường dẫn xuất (computed field), tính động qua `assignment.Submissions.Count` thay vì lưu dư thừa trong model hay trả toàn bộ mảng `Submissions`.

### Câu 5: Lỗi và giới hạn
- **Kiểm tra 3 nấc trong `SimpleGraphqlExecutor.Execute`:**
  1. **Truy vấn rỗng/khoảng trắng:** Trả `400 Bad Request` kèm thông báo `"Truy vấn GraphQL không được để trống."`.
  2. **Sai cấu trúc `assignments { ... }`:** Regex `^\s*(?:query(?:\s+[A-Za-z_]\w*)?\s*)?\{\s*assignments\s*\{([^{}]*)\}\s*\}\s*$` không khớp (ví dụ: truy vấn lồng, dùng argument, thêm root field khác, hoặc danh sách trường rỗng) -> trả `400 Bad Request`.
  3. **Trường không hợp lệ:** So sánh phân biệt hoa thường (`StringComparer.Ordinal`) bằng `.Except(SupportedAssignmentFields, StringComparer.Ordinal)` -> trả `400 Bad Request` và liệt kê các trường hợp lệ.
- **Giới hạn thiết kế hiện tại:** Chưa hỗ trợ truy vấn lồng (`submissions { status }`), tham số (`assignment(id: 1)`), alias, fragment hay `mutation` vì bộ phân tích chỉ dùng Regex một cấp cho bài thực hành cốt lõi.

---

## 2. Giải thích kỹ thuật

- **Vì sao dùng `Dictionary<string, object?>` ở Server:**
  C# là ngôn ngữ tĩnh; nếu serialize trực tiếp record `Assignment`, `System.Text.Json` sẽ xuất ra toàn bộ các thuộc tính cố định. Dùng `Dictionary<string, object?>` cho phép `ShapeAssignment` chỉ đưa vào đúng những khóa (key) mà client yêu cầu ở runtime, giữ nguyên kiểu dữ liệu gốc (`int`, `bool`, `string`) và loại bỏ hoàn toàn over-fetching.
- **Vì sao dùng `JsonElement` ở Client:**
  Vì tập trường trả về thay đổi tùy theo từng màn hình (SV chỉ có 3 trường, GV có 5 trường), việc tạo nhiều lớp DTO tĩnh ở client rất cồng kềnh. Dùng `JsonDocument` / `JsonElement` giúp client đọc linh hoạt các thuộc tính động trong `data.assignments` và đọc mảng `errors` khi gặp HTTP `400` mà không bị lỗi deserialize.
- **Vì sao kiến trúc EduSubmit giữ cả REST lẫn GraphQL:**
  - **REST (`GET /api/assignments`):** Đơn giản, tận dụng tốt HTTP caching, phù hợp cho các tác vụ tải toàn bộ tài nguyên, webhook, hoặc sau này mở rộng upload/download tệp bài nộp.
  - **GraphQL (`POST /graphql`):** Tối ưu băng thông cho các ứng dụng client/mobile có nhiều màn hình với nhu cầu trường dữ liệu khác nhau, tránh over-fetching (trả thừa `description` và mảng `submissions`) và giảm số vòng gọi API.

---

## 3. Kết quả đo dung lượng phản hồi (REST vs GraphQL)

Kết quả chạy thực tế từ `Submission.GraphqlClient` (đo bằng `Encoding.UTF8.GetByteCount` trên chuỗi JSON phản hồi từ `http://localhost:5000`):

| Phương thức | Endpoint / Truy vấn | Kích thước (bytes) | Ghi chú |
|---|---|---:|---|
| REST | `GET /api/assignments` | **833 bytes** | Trả toàn bộ `description`, `dueDate`, `maxPoints` và mảng `submissions` |
| GraphQL | `POST /graphql` (`{ assignments { id title isOpen } }`) | **226 bytes** | Chỉ trả 3 trường phục vụ màn hình danh sách SV |
| **Chênh lệch** | **Tiết kiệm được** | **607 bytes (72.87%)** | Giảm hơn 72% dung lượng truyền tải |

---

## 4. Bảng Phá thử (8 ca thí nghiệm)

| Thao tác | Dự đoán | Kết quả thật | Giải thích |
|---|---|---|---|
| 1. Sai hoa thường `Title`: `{ assignments { id Title } }` | Lỗi `400 Bad Request` vì tên trường phân biệt hoa thường | **HTTP 400 Bad Request**: `{"data":null,"errors":[{"message":"Trường không được hỗ trợ: Title. Các trường hợp lệ: id, title, description, dueDate, isOpen, submissionCount, maxPoints."}]}` | `SimpleGraphqlExecutor` dùng `StringComparer.Ordinal` nên `"Title"` không khớp `"title"` trong `SupportedAssignmentFields` (nấc 3). |
| 2. Truy vấn lồng `submissions { status }`: `{ assignments { id submissions { status } } }` | Lỗi `400 Bad Request` vì bộ Regex chỉ hỗ trợ một cấp | **HTTP 400 Bad Request**: `{"data":null,"errors":[{"message":"Truy vấn không đúng dạng hỗ trợ: { assignments { <fields> } }."}]}` | Regex yêu cầu phần bên trong `assignments { ... }` khớp `[^{}]*` (không chứa dấu ngoặc nhọn lồng nhau) nên bị loại ở nấc 2. |
| 3. Dùng argument `assignment(id: 1)`: `{ assignment(id: 1) { id title } }` | Lỗi `400 Bad Request` vì không hỗ trợ đối số và root `assignment` số ít | **HTTP 400 Bad Request**: `{"data":null,"errors":[{"message":"Truy vấn không đúng dạng hỗ trợ: { assignments { <fields> } }."}]}` | Bộ thực thi chỉ khớp đúng tên root `assignments` theo sau bởi `{ ... }` không có ngoặc tròn tham số `(id: 1)`, bị loại ở nấc 2. |
| 4. Trùng trường `id id title`: `{ assignments { id id title } }` | Thành công `200 OK`, kết quả chỉ có 1 khóa `id` và 1 khóa `title` | **HTTP 200 OK**: Trả về `assignments` với mỗi phần tử chỉ gồm `{"id": ..., "title": ...}` | `.Distinct(StringComparer.Ordinal)` loại bỏ các trường trùng lặp trước khi gọi `ShapeAssignment`, tránh lỗi trùng khóa trong `Dictionary`. |
| 5. Thêm trường gốc lạ `banana`: `{ assignments { id title } banana }` | Lỗi `400 Bad Request` vì có root field không hợp lệ ngoài `assignments` | **HTTP 400 Bad Request**: `{"data":null,"errors":[{"message":"Truy vấn không đúng dạng hỗ trợ: { assignments { <fields> } }."}]}` | Regex neo toàn chuỗi (`^...$`) chỉ chấp nhận duy nhất khối `assignments { ... }` bên trong `{ ... }` gốc, nên `banana` khiến cấu trúc sai ở nấc 2. |
| 6. Thiếu `Content-Type` khi `POST /graphql` | Lỗi `415 Unsupported Media Type` từ ASP.NET Core | **HTTP 415 Unsupported Media Type** (body rỗng) | Minimal API bind tham số `GraphqlRequest` từ JSON body; khi thiếu header `Content-Type: application/json`, framework từ chối trước khi vào handler. |
| 7. Gọi `GET /graphql` | Lỗi `405 Method Not Allowed` | **HTTP 405 Method Not Allowed** (body rỗng) | Endpoint chỉ đăng ký `app.MapPost("/graphql", ...)` mà không đăng ký `GET /graphql`, nên routing trả `405`. |
| 8. Sai khóa thân JSON `{"q": "{ assignments { id } }"}` | Lỗi `400 Bad Request` như truy vấn rỗng | **HTTP 400 Bad Request**: `{"data":null,"errors":[{"message":"Truy vấn GraphQL không được để trống."}]}` | JSON deserializer tìm thuộc tính `Query` (`query`). Vì khóa là `"q"`, `request.Query` nhận giá trị `null` và bị chặn ở nấc 1. |

