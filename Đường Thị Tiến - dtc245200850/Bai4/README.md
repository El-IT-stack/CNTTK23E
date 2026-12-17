# Bài 4: Các kiểu API phía máy khách – REST và GraphQL


## 2. Mục tiêu

- **GraphQL là gì:** GraphQL (Graph Query Language) là ngôn ngữ truy vấn API do Facebook phát triển (công bố năm 2015). Thay vì máy chủ quyết định sẵn hình dạng dữ liệu trả về cho từng URL như REST, GraphQL cung cấp một điểm cuối duy nhất (thường là `POST /graphql`) để máy khách mô tả chính xác các trường dữ liệu cần lấy.
- **Schema, Query, Resolver:**
  - **Schema (Lược đồ):** Bản hợp đồng kiểu chặt viết bằng SDL (Schema Definition Language) quy định các kiểu dữ liệu (`type Book`, `type Assignment`), các trường hợp lệ (`id`, `title`, ...), kiểu dữ liệu và điểm vào (`type Query`).
  - **Query (Truy vấn):** Văn bản yêu cầu do máy khách gửi lên máy chủ để mô tả danh sách trường cần đọc (ví dụ `query { assignments { id title isOpen } }`).
  - **Resolver (Bộ phân giải):** Hàm xử lý ở phía máy chủ dùng để lấy hoặc tính toán giá trị cho từng trường được yêu cầu (ví dụ đọc thuộc tính có sẵn, định dạng ngày `yyyy-MM-dd`, hoặc tính `submissionCount` từ `Submissions.Count`).
- **Vì sao máy khách có thể chọn trường dữ liệu:** Máy chủ phân tích truy vấn của máy khách, đối chiếu với danh sách trường hợp lệ trong lược đồ, rồi dựng phản hồi động chỉ gồm đúng các trường được yêu cầu. Nhờ đó giảm hiện tượng truy xuất thừa (*over-fetching*) và giảm số lượt gọi mạng (*under-fetching*).
- **Mối liên hệ giữa REST và GraphQL:** Cả REST và GraphQL đều hoạt động trên giao thức HTTP theo mô hình yêu cầu–phản hồi (*request–response*) với dữ liệu JSON. GraphQL không thay thế hoàn toàn REST mà bổ sung cho REST ở các màn hình cần tổng hợp hoặc tùy biến hình dạng dữ liệu linh hoạt.



## 3. Cấu trúc thư mục

## 4. Công nghệ sử dụng

- **Ngôn ngữ & nền tảng:** C#, .NET 10 (`net10.0`).
- **Máy chủ API:** ASP.NET Core Minimal API (`WebApplication`, `MapGet`, `MapPost`).
- **Máy khách:** `System.Net.Http.HttpClient` (`PostAsJsonAsync`, `GetAsync`, `ReadFromJsonAsync`).
- **Phân tích & định hình dữ liệu:** `System.Text.RegularExpressions.Regex`, `Dictionary<string, object?>`, `System.Text.Json.JsonElement`, `JsonDocument`.
- **Kiểm thử HTTP:** Tệp `requests.http` (dùng với extension REST Client trên VS Code).

---

## 5. Hướng dẫn chạy BookGraphql (Phần 2)

Mở thư mục `Bai4/BookGraphql`, chạy API và Client trên **hai terminal riêng biệt**:

**Terminal 1 – Biên dịch và chạy máy chủ API (cổng 5200):**

```powershell
cd BookGraphql
dotnet build
dotnet run --project src/BookGraphql.Api --urls http://localhost:5200
```

**Terminal 2 – Chạy máy khách Console:**

```powershell
cd BookGraphql
dotnet run --project src/BookGraphql.Client -- http://localhost:5200
```

---

## 6. Hướng dẫn chạy EduSubmit GraphQL (Phần 3)

Mở thư mục `Bai4/GraphqlSubmissionSystem`, chạy API và Client trên **hai terminal riêng biệt**:

**Terminal 1 – Biên dịch và chạy máy chủ API (cổng 5000):**

```powershell
cd GraphqlSubmissionSystem
dotnet build
dotnet run --project src/Submission.GraphqlApi --urls http://localhost:5000
```

**Terminal 2 – Chạy máy khách Console:**

```powershell
cd GraphqlSubmissionSystem
dotnet run --project src/Submission.GraphqlClient -- http://localhost:5000
```

---

## 7. Kết quả chạy thực tế

### 7.1. Kết quả chạy `BookGraphql` (3 truy vấn trên cùng `POST /graphql`)

![Kết quả chạy BookGraphql](./images/bai4.BookGraphql.png)

```text
Truy van rut gon - chi can id va title
--------------------------------------
{
  "books": [
    {
      "id": 1,
      "title": "C# in Depth"
    },
    {
      "id": 2,
      "title": "Designing Data-Intensive Applications"
    },
    {
      "id": 3,
      "title": "Clean Architecture"
    },
    {
      "id": 4,
      "title": "Concurrency in C# Cookbook"
    },
    {
      "id": 5,
      "title": "Pro ASP.NET Core"
    }
  ]
}

Truy van day du - tat ca cac truong
-----------------------------------
{
  "books": [
    {
      "id": 1,
      "title": "C# in Depth",
      "author": "Jon Skeet",
      "year": 2019,
      "genre": "Programming"
    },
    {
      "id": 2,
      "title": "Designing Data-Intensive Applications",
      "author": "Martin Kleppmann",
      "year": 2017,
      "genre": "Architecture"
    },
    {
      "id": 3,
      "title": "Clean Architecture",
      "author": "Robert C. Martin",
      "year": 2017,
      "genre": "Architecture"
    },
    {
      "id": 4,
      "title": "Concurrency in C# Cookbook",
      "author": "Stephen Cleary",
      "year": 2019,
      "genre": "Programming"
    },
    {
      "id": 5,
      "title": "Pro ASP.NET Core",
      "author": "Adam Freeman",
      "year": 2023,
      "genre": "Web"
    }
  ]
}

Truy van loi - yeu cau truong khong ho tro
------------------------------------------
Loi 400: Truong khong ho tro: price. Cac truong ho tro: id, title, author, year, genre.
```

### 7.2. Kết quả chạy `EduSubmit GraphQL` (2 truy vấn hợp lệ, 1 truy vấn lỗi, đo kích thước byte)

![Kết quả chạy EduSubmit GraphQL](./images/bai4.2.png)

```text
Man hinh 1 - Danh sach cho sinh vien (id, title, isOpen)
--------------------------------------------------------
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

Man hinh 2 - Bang dieu khien giang vien (id, title, dueDate, submissionCount)
-----------------------------------------------------------------------------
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

Man hinh 3 - Truy van loi (truong khong ho tro: score)
------------------------------------------------------
Loi 400: Truong khong ho tro: score. Cac truong ho tro: id, title, description, dueDate, isOpen, maxPoints, submissionCount.

So sanh kich thuoc phan hoi cho man hinh danh sach (UTF-8 byte)
---------------------------------------------------------------
REST    GET  /api/assignments : 637 byte (du moi truong)
GraphQL POST /graphql         : 189 byte (id, title, isOpen)
Tiet kiem                     : 448 byte (70,3%)
```

- **Kiểm tra trường không hỗ trợ (`score`):** Máy chủ dừng ngay ở bước kiểm tra lược đồ (nấc 3 trong `SimpleGraphqlExecutor`), trả về mã HTTP `400 Bad Request` kèm danh sách các trường hợp lệ (`id, title, description, dueDate, isOpen, maxPoints, submissionCount`). Máy khách đọc `errors` trước khi đọc `data` nên hiển thị thông báo lỗi an toàn, không bị sập.
- **So sánh kích thước phản hồi REST vs GraphQL:**
  - `GET /api/assignments` (REST trả đủ toàn bộ thông tin bài tập và mảng `submissions`): **637 byte**.
  - `POST /graphql` (chỉ chọn `id`, `title`, `isOpen`): **189 byte**.
  - GraphQL giảm **448 byte** (tiết kiệm **70,3%** dung lượng truyền tải) ngay cả khi dữ liệu mẫu chỉ có 3 bài tập (số đo thực tế khác nhẹ so với con số minh họa `596` vs `207` byte trong tài liệu do có thêm trường `maxPoints` của bài tập mở rộng BT1 và không lặp lại mô tả dài).

---

## 8. Giải thích thiết kế – 5 câu hỏi (áp dụng cho EduSubmit)

1. **Màn hình cần những trường nào?**
   - Màn hình danh sách sinh viên cần: `id`, `title`, `isOpen`.
   - Màn hình bảng điều khiển giảng viên cần: `id`, `title`, `dueDate`, `submissionCount`.
   - Ngoài ra hệ thống còn hỗ trợ các trường: `description`, `maxPoints`.
2. **Kiểu dữ liệu và quan hệ là gì?**
   - Kiểu `Assignment` gồm: `id: ID!`, `title: String!`, `description: String`, `dueDate: String`, `isOpen: Boolean!`, `maxPoints: Int!`, `submissionCount: Int!`.
   - Quan hệ trong bộ nhớ: một `Assignment` có nhiều `Submission` (`List<Submission>` gồm `studentCode` và `status`).
3. **Điểm vào nằm ở đâu?**
   - Điểm vào trong lược đồ là `Query.assignments` (danh sách bài tập), tiếp nhận qua một điểm cuối HTTP duy nhất là `POST /graphql`.
4. **Resolver lấy dữ liệu từ đâu?**
   - Các trường `id`, `title`, `description`, `isOpen`, `maxPoints` lấy trực tiếp từ thuộc tính của `Assignment` lưu trong bộ nhớ (`List<Assignment>`).
   - Trường `dueDate` định dạng `DateOnly` thành chuỗi `yyyy-MM-dd`.
   - Trường `submissionCount` là trường tính toán từ `assignment.Submissions.Count` thay vì trả toàn bộ mảng `submissions`.
5. **Xử lý lỗi và giới hạn như thế nào?**
   - Kiểm tra tuần tự theo 3 nấc: (1) truy vấn rỗng, (2) sai cú pháp `query { assignments { ... } }`, (3) có trường không nằm trong `SupportedAssignmentFields` (phân biệt hoa/thường theo `StringComparer.Ordinal`).
   - Nếu vi phạm bất kỳ nấc nào -> dừng trước khi định hình dữ liệu, trả về HTTP `400 Bad Request` cùng `{ "data": null, "errors": [...] }`.
   - Phiên bản học tập dùng Regex nên chưa hỗ trợ truy vấn lồng, tham số (`argument`), bí danh (`alias`) hoặc `mutation`.

---

## 9. Vì sao sử dụng `Dictionary` và `JsonElement`?

- **Ở phía máy chủ (`Dictionary<string, object?>`):**
  - Nếu dùng một class/record C# cố định để trả JSON, các thuộc tính không được hỏi vẫn xuất hiện trong JSON với giá trị `null` hoặc mặc định.
  - `Dictionary<string, object?>` cho phép thêm **đúng các khóa tương ứng với trường máy khách yêu cầu**, nên trường nào không hỏi sẽ hoàn toàn vắng mặt trong JSON phản hồi.
- **Ở phía máy khách (`JsonElement` / `JsonDocument`):**
  - Vì mỗi truy vấn GraphQL tạo ra một hình dạng JSON khác nhau (màn hình sinh viên có 3 trường, màn hình giảng viên có 4 trường...), nếu dùng DTO cố định sẽ phải tạo rất nhiều class/record riêng lẻ.
  - `JsonElement` cho phép kiểm tra linh hoạt khóa `"errors"` trước khi đọc `"data"`, rồi hiển thị hoặc trích xuất đúng các trường có trong phản hồi mà không bị ràng buộc bởi một kiểu C# cứng nhắc.

---

## 10. Khi nào chọn REST, khi nào chọn GraphQL?

- **Ưu tiên chọn REST khi:**
  - Thao tác CRUD trên tài nguyên có ranh giới rõ ràng, hình dạng dữ liệu ít thay đổi (ví dụ: tạo bài tập, nộp bài `POST /api/assignments/{id}/submissions`, tải tệp đính kèm, đọc chi tiết một lượt nộp `GET /api/submissions/{id}`).
  - Cần tận dụng cơ chế bộ nhớ đệm HTTP sẵn có (`GET`, `ETag`, `Cache-Control`, CDN/proxy).
  - Cần cung cấp API đơn giản, dễ tài liệu hóa cho bên thứ ba.
- **Ưu tiên chọn GraphQL khi:**
  - Ứng dụng có nhiều màn hình hoặc nhiều loại thiết bị (web, di động) cần các tổ hợp trường khác nhau từ cùng một tập dữ liệu.
  - Cần tiết kiệm băng thông, tránh *over-fetching* và giảm số lượt gọi mạng (*under-fetching*).
- **Kết hợp trong EduSubmit:**
  - Không thay thế hoàn toàn REST bằng GraphQL. EduSubmit dùng **đồng thời cả ba cơ chế** trên cùng kho dữ liệu:
    - **REST:** cho các thao tác cốt lõi (tạo bài tập, nộp bài, đọc trạng thái chuẩn xác của lượt nộp).
    - **GraphQL:** cho các màn hình đọc tổ hợp dữ liệu linh hoạt (danh sách rút gọn cho sinh viên, bảng điều khiển giảng viên).
    - **SignalR:** cho kênh máy chủ chủ động đẩy biến động trạng thái bài nộp theo thời gian thực.

---

## 11. Bảng phá thử thực tế

### 11.1. Bảng phá thử Phần 2 – `BookGraphql` (cổng `5200`)

| Thao tác | Dự đoán | Kết quả thực tế | Giải thích |
|---|---|---|---|
| Gửi `{ books { Title } }` | Lỗi 400 do sai chữ hoa | HTTP `400 Bad Request`: `{"data":null,"errors":["Truong khong ho tro: Title. Cac truong ho tro: id, title, author, year, genre."]}` | Máy chủ đối chiếu tên trường bằng `StringComparer.Ordinal` nên phân biệt chữ hoa/chữ thường (`Title` khác `title`). |
| Gửi `{ book(id: 3) { title } }` | Lỗi 400 do sai cú pháp chuẩn của bản tối giản | HTTP `400 Bad Request`: `{"data":null,"errors":["Truy van can co dang: query { books { id title } }."]}` | Regex chỉ khớp mẫu `books { ... }`; bản tối giản chưa hỗ trợ trường `book` có argument. |
| Gửi thân `{"query": ""}` | Lỗi 400 báo truy vấn rỗng | HTTP `400 Bad Request`: `{"data":null,"errors":["Truy van GraphQL khong duoc rong."]}` | Bị chặn ngay ở nấc 1 (`string.IsNullOrWhiteSpace(query)`). |
| Bỏ header `Content-Type` khi `POST /graphql` | Lỗi 415 từ ASP.NET Core | HTTP `415 Unsupported Media Type` (`Expected a supported JSON media type but got ""`) | Model binding của Minimal API yêu cầu header `Content-Type: application/json`. |
| Gọi `GET /graphql` | Lỗi 405 sai phương thức HTTP | HTTP `405 Method Not Allowed` | Máy chủ chỉ ánh xạ `app.MapPost("/graphql", ...)`, không ánh xạ `MapGet`. |
| Tắt máy chủ rồi chạy `BookGraphql.Client` | Máy khách không kết nối được tới cổng `5200` | In thông báo `Loi ket noi: No connection could be made because the target machine actively refused it. (localhost:5200)` và không bị sập | API và Client là hai tiến trình độc lập giao tiếp qua HTTP; Client bắt `HttpRequestException` để báo lỗi an toàn. |

### 11.2. Bảng phá thử Phần 3 – `EduSubmit GraphQL` (cổng `5000`)

| Thao tác | Dự đoán | Kết quả thực tế | Giải thích |
|---|---|---|---|
| Gửi `{ assignments { Title } }` | Lỗi 400 báo không hỗ trợ trường `Title` | HTTP `400 Bad Request`: `{"data":null,"errors":["Truong khong ho tro: Title. Cac truong ho tro: id, title, description, dueDate, isOpen, maxPoints, submissionCount."]}` | Danh sách `SupportedAssignmentFields` kiểm tra phân biệt hoa thường bằng `StringComparer.Ordinal`. |
| Gửi `{ assignments { title submissions { status } } }` | Lỗi 400 do chưa hỗ trợ truy vấn lồng | HTTP `400 Bad Request`: `{"data":null,"errors":["Truy van can co dang: query { assignments { id title } }."]}` | Bộ phân tích Regex `[A-Za-z\s]+?` không đọc được cặp `{ }` lồng nhau bên trong `assignments`. |
| Gửi `{ assignment(id: 1) { title } }` | Lỗi 400 do chưa hỗ trợ argument | HTTP `400 Bad Request`: `{"data":null,"errors":["Truy van can co dang: query { assignments { id title } }."]}` | `SimpleGraphqlExecutor` chỉ hỗ trợ điểm vào `assignments` không tham số. |
| Gửi `{ assignments { id id title } }` | Thành công 200 và bỏ trường trùng | HTTP `200 OK`: `{"data":{"assignments":[{"id":1,"title":"Bai tap REST API"},{"id":2,"title":"Bai tap SignalR"},{"id":3,"title":"Bai tap GraphQL"}]},"errors":null}` | `ParseAssignmentFields` gọi `.Distinct(StringComparer.Ordinal)` nên trường `id` chỉ giữ lại một lần. |
| Gửi `POST /graphql` thiếu `Content-Type` | Lỗi 415 | HTTP `415 Unsupported Media Type` | ASP.NET Core từ chối thân yêu cầu không có `application/json`. |
| Gọi `GET /graphql?query={assignments{id}}` | Lỗi 405 | HTTP `405 Method Not Allowed` | Điểm cuối `/graphql` chỉ nhận phương thức `POST`. |
| Gửi thân `{"q": "{ assignments { id } }"}` | Lỗi 400 báo rỗng | HTTP `400 Bad Request`: `{"data":null,"errors":["Truy van GraphQL khong duoc rong."]}` | Sai tên khóa JSON (`q` thay vì `query`) nên thuộc tính `request.Query` nhận giá trị `null` và bị chặn ở nấc 1. |
