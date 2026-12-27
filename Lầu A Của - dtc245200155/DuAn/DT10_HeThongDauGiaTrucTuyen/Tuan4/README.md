# Bài 4: Các kiểu API phía máy khách – REST và GraphQL (Tuần 4)

## 1. Giới thiệu bài thực hành

- **Sinh viên thực hiện:** Lầu A Của
- **Mã sinh viên:** DTC245200155
- **Lớp:** CNTTK23E
- **Học phần:** Phát triển ứng dụng phân tán
- **Đề tài nhóm/cá nhân:** DT10 – Hệ thống đấu giá trực tuyến (`DT10_HeThongDauGiaTrucTuyen`)
- **Phạm vi thực hành Tuần 4:** Khảo sát, thực hành đối chiếu giữa **REST** và **GraphQL** thông qua 2 hệ thống độc lập bằng .NET 10 ASP.NET Core Minimal API:
  1. **Phần luyện tập (`BookGraphql`):** Nắm vững cơ chế chọn trường động, kiểm tra truy vấn 4 nấc, định hình dữ liệu bằng `Dictionary` và xử lý lỗi GraphQL.
  2. **Sản phẩm chính (`GraphqlSubmissionSystem` – EduSubmit GraphQL):** Áp dụng GraphQL vào hệ thống quản lý bài tập và lượt nộp EduSubmit kèm đối chiếu kích thước byte thực tế với REST (`GET /api/assignments`).
- **Nhánh Git thực hiện:** `duan-tuan4-dtc245200155`

---

## 2. Mục tiêu

1. Hiểu rõ bản chất và sự đánh đổi giữa **REST** (nhiều endpoint theo tài nguyên, cấu trúc JSON cố định, tận dụng HTTP caching/status code) và **GraphQL** (một endpoint `/graphql`, client tự quyết định các trường cần lấy).
2. Phân biệt và giải quyết vấn đề **Over-fetching** (lấy dư dữ liệu không dùng) và **Under-fetching** (phải gọi nhiều request lồng nhau để đủ dữ liệu cho một màn hình).
3. Nắm vững các khái niệm cốt lõi của GraphQL: **Schema**, **SDL (Schema Definition Language)**, **Query**, **Mutation**, **Resolver**, **Argument**, **Variable**, **Alias** và cấu trúc phản hồi **`data` / `errors`**.
4. Tự xây dựng bộ thực thi GraphQL tối giản (`SimpleGraphqlExecutor`) gồm kiểm tra đầu vào, phân tích trường yêu cầu, kiểm tra lược đồ phân biệt hoa/thường và định hình JSON bằng `Dictionary<string, object?>`.
5. Đo đạc thực tế bằng số liệu thật (không dùng số giả) mức tiết kiệm băng thông giữa REST và GraphQL qua 1 lần gọi và 10 lần gọi (BT3), đồng thời mở rộng trường `maxPoints` (BT1), phân tích truy vấn lồng (BT2) và viết SDL bảng điều khiển giảng viên (BT4).

---

## 3. Công nghệ sử dụng

- **Ngôn ngữ & Nền tảng:** C# / .NET 10 (`10.0.402`)
- **Máy chủ API:** ASP.NET Core Minimal API (`MapGet`, `MapPost`)
- **Máy khách Console:** `HttpClient` (`System.Net.Http.Json`, `System.Text.Json`, `Stopwatch`)
- **Kiểm thử HTTP:** `curl.exe`, tệp `requests.http`
- **Công cụ & Quản lý mã nguồn:** Windows PowerShell 5.1, Visual Studio Code, Git

---

## 4. Cấu trúc dự án

```text
Tuan4/
├── .gitignore
├── Directory.Build.props
├── nuget.config
├── README.md
├── BookGraphql/
│   ├── BookGraphql.slnx
│   ├── requests.http
│   └── src/
│       ├── BookGraphql.Api/
│       │   ├── BookGraphql.Api.csproj
│       │   ├── Program.cs
│       │   └── Properties/launchSettings.json
│       └── BookGraphql.Client/
│           ├── BookGraphql.Client.csproj
│           └── Program.cs
└── GraphqlSubmissionSystem/
    ├── GraphqlSubmissionSystem.slnx
    ├── requests.http
    └── src/
        ├── Submission.GraphqlApi/
        │   ├── Submission.GraphqlApi.csproj
        │   ├── Program.cs
        │   ├── SimpleGraphqlExecutor.cs
        │   └── Properties/launchSettings.json
        └── Submission.GraphqlClient/
            ├── Submission.GraphqlClient.csproj
            └── Program.cs
```

> Tất cả file build trung gian (`bin/`, `obj/`) được loại trừ bởi `.gitignore` và không có trong Git.

---

## 5. Hướng dẫn chạy chương trình

### A. Build cả hai solution (từ thư mục `Tuan4/`)

```powershell
dotnet build BookGraphql/BookGraphql.slnx --no-restore -m:1
dotnet build GraphqlSubmissionSystem/GraphqlSubmissionSystem.slnx --no-restore -m:1
```

### B. Chạy phần luyện tập `BookGraphql` (cổng `5200`)

- **Terminal 1 – Máy chủ `BookGraphql.Api`:**
  ```powershell
  cd BookGraphql/src/BookGraphql.Api
  dotnet run --urls http://localhost:5200
  ```
- **Terminal 2 – Máy khách `BookGraphql.Client`:**
  ```powershell
  cd BookGraphql/src/BookGraphql.Client
  dotnet run -- http://localhost:5200
  ```

### C. Chạy sản phẩm `GraphqlSubmissionSystem` – EduSubmit GraphQL (cổng `5000`)

- **Terminal 1 – Máy chủ `Submission.GraphqlApi`:**
  ```powershell
  cd GraphqlSubmissionSystem/src/Submission.GraphqlApi
  dotnet run --urls http://localhost:5000
  ```
- **Terminal 2 – Máy khách `Submission.GraphqlClient`:**
  ```powershell
  cd GraphqlSubmissionSystem/src/Submission.GraphqlClient
  dotnet run -- http://localhost:5000
  ```

---

## 6. Các API, lý thuyết GraphQL và truy vấn thực hành

### 6.1. Phần A – Tóm tắt kiến thức & thực hành GraphQL

- **Over-fetching:** REST `GET /api/assignments` trả về toàn bộ trường (`description`, `submissions`, `maxPoints`...) ngay cả khi màn hình danh sách sinh viên chỉ cần `id`, `title`, `isOpen`. GraphQL giải quyết bằng cách chỉ gửi những trường nằm trong selection set.
- **Under-fetching:** Khi màn hình tổng quan cần dữ liệu từ nhiều tài nguyên (ví dụ bài tập + danh sách lượt nộp + thống kê sinh viên), REST thường buộc client gọi nhiều endpoint nối tiếp (`N + 1` requests). GraphQL cho phép gom các quan hệ liên kết vào một truy vấn duy nhất.
- **Schema & SDL (Schema Definition Language):** Hợp đồng mô tả các kiểu (`type`), trường (`field`) và phép toán (`Query`, `Mutation`) mà server hỗ trợ. Ví dụ SDL:
  ```graphql
  type Book {
    id: Int!
    title: String!
    author: String!
    year: Int!
    genre: String!
  }

  type Query {
    books: [Book!]!
    book(id: Int!): Book
  }

  type Mutation {
    addBook(title: String!, author: String!, year: Int!, genre: String!): Book!
  }
  ```
- **Resolver:** Hàm xử lý ứng với từng trường trong schema để lấy hoặc tính giá trị thực tế (ví dụ `submissionCount` trong `ShapeAssignment` được resolver tính từ `assignment.Submissions.Count`, không phải thuộc tính lưu cứng).
- **Truy vấn mẫu với Argument, Variable và Alias (tham khảo chuẩn GraphQL):**
  ```graphql
  query GetBookById($bookId: Int!) {
    firstPick: book(id: $bookId) {
      id
      title
    }
    secondPick: book(id: 2) {
      id
      bookName: title
    }
  }
  ```
- **Xử lý lỗi trong GraphQL:** Mọi phản hồi trả về JSON thống nhất gồm `{ "data": ..., "errors": ... }`. Trong bộ thực thi tối giản (`BookGraphql.Api` và `Submission.GraphqlApi`), truy vấn sai cú pháp, rỗng hoặc chứa trường không tồn tại trả về HTTP `400 Bad Request` kèm mảng `errors` để client dễ bắt lỗi.

### 6.2. Các endpoint của `BookGraphql.Api` (`http://localhost:5200`)

- `GET /`: Trả về `{ "service": "BookGraphqlApi", "graphqlEndpoint": "/graphql" }`.
- `POST /graphql`: Nhận `{ "query": "..." }`, hỗ trợ 5 trường của `Book` (`id`, `title`, `author`, `year`, `genre`).

### 6.3. Các endpoint & truy vấn của `Submission.GraphqlApi` (`http://localhost:5000`)

- `GET /`: Trả về thông tin dịch vụ (`service`, `graphqlEndpoint`, `restEndpoint`).
- `GET /api/assignments`: Endpoint REST trả về toàn bộ danh sách 3 bài tập mẫu kèm `submissions` và `maxPoints` để đối chiếu dung lượng và thời gian với GraphQL.
- `POST /graphql`: Điểm cuối GraphQL duy nhất hỗ trợ các trường `Assignment`: `id`, `title`, `description`, `dueDate` (định dạng `yyyy-MM-dd`), `isOpen`, `submissionCount`, và `maxPoints` (BT1).

#### Hai màn hình chính của EduSubmit GraphQL:
1. **Danh sách gọn cho sinh viên (`id`, `title`, `isOpen`):**
   ```graphql
   query {
     assignments {
       id
       title
       isOpen
     }
   }
   ```
2. **Bảng điều khiển giảng viên (`id`, `title`, `dueDate`, `submissionCount`):**
   ```graphql
   query {
     assignments {
       id
       title
       dueDate
       submissionCount
     }
   }
   ```
3. **Truy vấn mở rộng BT1 (`maxPoints`):**
   ```graphql
   query {
     assignments {
       id
       title
       maxPoints
     }
   }
   ```
4. **Truy vấn lỗi kiểm tra trường không hỗ trợ (`score`):**
   ```graphql
   query {
     assignments {
       id
       score
     }
   }
   ```

---

## 7. Trả lời 5 câu hỏi thiết kế

1. **Vì sao hệ thống chỉ dùng một endpoint `POST /graphql` thay vì nhiều endpoint như REST (`/api/assignments`, `/api/assignments/{id}/submissions`)?**
   - Trong GraphQL, ý định truy vấn nằm trong phần thân truy vấn (`query { ... }`) gửi qua `POST /graphql` chứ không mã hóa vào đường dẫn URL. Điều này giúp một điểm cuối duy nhất phục vụ được nhiều màn hình khác nhau (màn hình sinh viên, màn hình giảng viên) mà không cần tạo thêm endpoint riêng cho từng giao diện.
2. **Vì sao phải kiểm tra truy vấn qua nhiều nấc (rỗng → cú pháp → danh sách trường hợp lệ) trước khi thực thi resolver?**
   - Kiểm tra tuần tự giúp chặn sớm các đầu vào rác hoặc truy vấn chứa trường không tồn tại trong schema (bao gồm sai hoa/thường như `Title`), trả về thông báo lỗi chính xác trong `errors` với HTTP `400`, tránh lỗi runtime hoặc rò rỉ dữ liệu ngoài hợp đồng API.
3. **Vì sao trường `submissionCount` không lưu cứng trong `record Assignment` mà được tính trong `ShapeAssignment`?**
   - `submissionCount` là dữ liệu dẫn xuất từ `assignment.Submissions.Count`. Nếu chỉ yêu cầu `id`, `title`, `isOpen`, server không cần tính `submissionCount`; khi có lượt nộp mới, giá trị được tính động luôn nhất quán với danh sách `Submissions` và đúng tinh thần **Resolver theo trường** của GraphQL.
4. **Tại sao giao thức vẫn giữ song song `GET /api/assignments` trong bài thực hành này?**
   - Dùng làm mốc đối chiếu trực tiếp giữa REST (trả cố định toàn bộ DTO gồm cả `description`, `submissions`) và GraphQL (chỉ trả trường được yêu cầu) trên cùng tập dữ liệu mẫu, qua đó đo được phần trăm byte tiết kiệm một cách khách quan.
5. **Trong thực tế sản xuất, khi truy vấn phức tạp hơn (lồng nhiều cấp, biến, alias, phân trang), nên tự parse bằng Regex hay dùng thư viện như HotChocolate?**
   - `SimpleGraphqlExecutor` dùng Regex rất phù hợp để học và minh họa bản chất bên trong GraphQL. Tuy nhiên ở hệ thống lớn có truy vấn lồng nhau, fragments, introspection và biến `$var`, Regex sẽ không đủ mạnh và dễ bỏ sót trường hợp biên; khi đó nên dùng engine GraphQL chuẩn (như HotChocolate trên .NET) để có AST parser, validation và DataLoader tối ưu N+1.

---

## 8. Vì sao sử dụng `Dictionary<string, object?>` và `JsonElement`

- **Ở phía máy chủ (`Dictionary<string, object?>` trong `ShapeBook` và `ShapeAssignment`):**
  - Kiểu C# tĩnh như `record Assignment(...)` khi serialize sang JSON luôn xuất **toàn bộ** các thuộc tính cố định, không thể ẩn bớt trường tùy theo từng truy vấn của client.
  - Dùng `Dictionary<string, object?>` cho phép thêm **đúng những khóa (`key`) có trong `requestedFields`** và gán giá trị tương ứng (`dueDate` định dạng `yyyy-MM-dd`, `submissionCount` tính từ `.Count`), nhờ vậy JSON trả về gọn đúng hình dạng yêu cầu.
- **Ở phía máy khách (`JsonElement? Data` trong `Submission.GraphqlClient` và `BookGraphql.Client`):**
  - Hình dạng `data` thay đổi linh hoạt theo từng câu `query` (lúc chỉ có `id, title, isOpen`, lúc có `dueDate, submissionCount`, lúc có `maxPoints`).
  - `System.Text.Json.JsonElement` cho phép client deserialize mọi cấu trúc JSON hợp lệ mà không phải định nghĩa hàng loạt DTO riêng lẻ cho từng truy vấn, đồng thời dễ dàng kiểm tra `Errors` trước khi đọc `Data`.

---

## 9. So sánh REST và GraphQL

| Tiêu chí | REST (`GET /api/assignments`) | GraphQL (`POST /graphql`) |
|---|---|---|
| **Số lượng endpoint** | Nhiều endpoint theo tài nguyên/chức năng | Một endpoint duy nhất (`/graphql`) |
| **Hình dạng dữ liệu trả về** | Cố định theo DTO server quy định | Linh hoạt, client chọn đúng các trường cần dùng |
| **Over-fetching / Under-fetching** | Dễ gặp cả hai khi một API phục vụ nhiều màn hình | Giảm mạnh Over-fetching và gom Under-fetching |
| **Kích thước phản hồi đo thực tế** | **637 byte** (trả đủ mọi trường) | **189 byte** (`id, title, isOpen`) – tiết kiệm **70,3%** |
| **HTTP Caching & Status code** | Tận dụng tốt cache HTTP (`GET`) và mã 200/404/400 | Chủ yếu dùng `POST`, cần chiến lược cache riêng (theo query/normalized cache) |
| **Độ phức tạp triển khai** | Đơn giản, chuẩn hóa tự nhiên với ASP.NET Minimal API | Cần parser, schema/resolver và kiểm soát độ sâu truy vấn |

---

## 10. Kết quả kiểm thử thực tế

### 10.1. Kết quả build và kiểm thử `BookGraphql` (`http://localhost:5200`)

- `dotnet build BookGraphql/BookGraphql.slnx --no-restore -m:1`: **Build succeeded – 0 Warning(s), 0 Error(s)**.
- Khi chạy `BookGraphql.Client`:
  - `compactQuery` (`id`, `title`): HTTP `200`, dung lượng **227 byte**.
  - `fullQuery` (`id`, `title`, `author`, `year`, `genre`): HTTP `200`, dung lượng **541 byte**.
  - `invalidQuery` (`id`, `price`): HTTP `400`, in `Loi 400: Truong khong ho tro: price.` và không sập client.
  - Khi tắt server: in `HttpRequestException: No connection could be made because the target machine actively refused it. (localhost:5200)` và thoát an toàn.

### 10.2. Kết quả chạy `GraphqlSubmissionSystem` (`http://localhost:5000`)

- `dotnet build GraphqlSubmissionSystem/GraphqlSubmissionSystem.slnx --no-restore -m:1`: **Build succeeded – 0 Warning(s), 0 Error(s)**.
- Kết quả chạy thực tế từ `Submission.GraphqlClient`:
  - **Màn hình danh sách sinh viên (`id`, `title`, `isOpen`):**
    ```json
    {
      "assignments": [
        { "id": 1, "title": "Bai tap REST API", "isOpen": true },
        { "id": 2, "title": "Bai tap SignalR", "isOpen": true },
        { "id": 3, "title": "Bai tap GraphQL", "isOpen": false }
      ]
    }
    ```
  - **Màn hình bảng điều khiển giảng viên (`id`, `title`, `dueDate`, `submissionCount`):**
    ```json
    {
      "assignments": [
        { "id": 1, "title": "Bai tap REST API", "dueDate": "2026-03-15", "submissionCount": 2 },
        { "id": 2, "title": "Bai tap SignalR", "dueDate": "2026-03-22", "submissionCount": 1 },
        { "id": 3, "title": "Bai tap GraphQL", "dueDate": "2026-03-29", "submissionCount": 0 }
      ]
    }
    ```
  - **BT1 (`id`, `title`, `maxPoints`):** Trả về `maxPoints: 10` cho cả 3 bài tập (**191 byte**, HTTP `200`).
  - **Truy vấn lỗi (`id`, `score`):** `Loi 400: Truong khong ho tro: score.` (client đọc `Errors` và không bị sập).

### 10.3. Kết quả đo dung lượng & hiệu năng thực tế (Bước 7 & BT3)

- **Bước 7 – So sánh 1 lần gọi (màn hình danh sách sinh viên `id, title, isOpen`):**
  - `REST    GET  /api/assignments`: **637 byte** (đủ mọi trường: `description`, `submissions`, `maxPoints`, ...)
  - `GraphQL POST /graphql`: **189 byte** (`id`, `title`, `isOpen`)
  - **Mức tiết kiệm thực tế:** **70,3%**
- **BT3 – Gọi REST và GraphQL 10 lần liên tiếp (`id, title`):**
  - `REST    GET  /api/assignments (x10)`: **6370 byte** | **2.98 ms**
  - `GraphQL POST /graphql         (x10)`: **1460 byte** | **2.79 ms**

### 10.4. Kiểm thử 14 ca trong `GraphqlSubmissionSystem/requests.http`

| STT | Request | HTTP mong đợi | HTTP thực tế | Dung lượng / Phản hồi ghi nhận |
|---|---|---|---|---|
| 1 | `GET /` | 200 | 200 | `{"service":"GraphqlSubmissionSystem","graphqlEndpoint":"/graphql","restEndpoint":"/api/assignments"}` |
| 2 | `GET /api/assignments` | 200 | 200 | **637 byte** (đầy đủ 3 bài tập, `submissions`, `maxPoints`) |
| 3 | `POST /graphql` (`id title isOpen`) | 200 | 200 | **189 byte** (`data.assignments` 3 phần tử, `errors: null`) |
| 4 | `POST /graphql` (`id title dueDate submissionCount`) | 200 | 200 | **275 byte** (`dueDate` dạng `yyyy-MM-dd`, `submissionCount`: 2, 1, 0) |
| 5 | `POST /graphql` (`id title maxPoints` – BT1) | 200 | 200 | **191 byte** (`maxPoints: 10`) |
| 6 | `POST /graphql` (`id score`) | 400 | 400 | `{"data":null,"errors":["Truong khong ho tro: score."]}` |
| 7 | `POST /graphql` (`"query": ""`) | 400 | 400 | `{"data":null,"errors":["Truy van GraphQL khong duoc rong."]}` |
| 8 | `POST /graphql` (`{ assignments { Title } }`) | 400 | 400 | `{"data":null,"errors":["Truong khong ho tro: Title."]}` |
| 9 | `POST /graphql` (`{ assignments { title submissions { status } } }`) | 400 | 400 | `{"data":null,"errors":["Truy van can co dang: query { assignments { id title } }."]}` |
| 10 | `POST /graphql` (`{ assignment(id: 1) { title } }`) | 400 | 400 | `{"data":null,"errors":["Truy van can co dang: query { assignments { id title } }."]}` |
| 11 | `POST /graphql` (`{ assignments { id id title } }`) | 200 | 200 | **146 byte** (lọc trùng trường `id` bằng `Distinct`) |
| 12 | `POST /graphql` (thiếu `Content-Type`) | 415 | 415 | HTTP 415 Unsupported Media Type |
| 13 | `GET /graphql?query=...` | 405 | 405 | HTTP 405 Method Not Allowed |
| 14 | `POST /graphql` (`{"q": "..."}`) | 400 | 400 | `{"data":null,"errors":["Truy van GraphQL khong duoc rong."]}` |

---

## 11. Bảng phá thử (dự đoán trước – kết quả thực tế – giải thích)

### 11.1. Bảng phá thử `BookGraphql` (6 ca)

| STT | Thao tác phá thử | Dự đoán | Kết quả thực tế | Giải thích |
|---|---|---|---|---|
| 1 | Gửi trường không có trong lược đồ (`price`) | HTTP `400`, trả mảng `errors` nêu rõ `price` | HTTP `400`: `{"data":null,"errors":["Truong khong ho tro: price."]}` | Nấc 3 đối chiếu với `supportedFields` (`HashSet`) phát hiện `price` không hợp lệ |
| 2 | Gửi truy vấn rỗng `{"query": ""}` | HTTP `400`, báo lỗi truy vấn rỗng | HTTP `400`: `{"data":null,"errors":["Truy van GraphQL khong duoc rong."]}` | Nấc 1 chặn ngay chuỗi null hoặc toàn khoảng trắng |
| 3 | Gửi sai hoa/thường tên trường (`Title`) | HTTP `400`, báo lỗi trường không hỗ trợ | HTTP `400`: `{"data":null,"errors":["Truong khong ho tro: Title."]}` | GraphQL phân biệt hoa/thường và dùng `StringComparer.Ordinal` |
| 4 | Dùng argument chưa hỗ trợ (`book(id: 3)`) | HTTP `400`, báo lỗi cú pháp | HTTP `400`: `{"data":null,"errors":["Truy van can co dang: query { books { id title } }."]}` | Regex chỉ nhận `books { ... }`, chưa hỗ trợ đối số `book(id: ...)` |
| 5 | Gửi `GET /graphql` thay vì `POST` | HTTP `405 Method Not Allowed` | HTTP `405` | API chỉ ánh xạ `MapPost("/graphql")` |
| 6 | Gửi `POST /graphql` thiếu header `Content-Type` | HTTP `415 Unsupported Media Type` | HTTP `415` | Minimal API từ chối body không có `application/json` |

### 11.2. Bảng phá thử `GraphqlSubmissionSystem` – EduSubmit GraphQL (9 ca)

| STT | Thao tác phá thử | Dự đoán | Kết quả thực tế | Giải thích |
|---|---|---|---|---|
| 1 | Chạy `Submission.GraphqlClient` khi API chưa bật | Bắt `HttpRequestException`, không sập app | In `Loi ket noi (HttpRequestException): No connection could be made...` và thoát êm | Bọc `try/catch (HttpRequestException)` quanh lời gọi `HttpClient` |
| 2 | Truy vấn trường `score` không tồn tại | HTTP `400`, client in lỗi và chạy tiếp | HTTP `400`: `Truong khong ho tro: score.`, client không sập | `SimpleGraphqlExecutor` lọc `Except(SupportedAssignmentFields, StringComparer.Ordinal)` |
| 3 | Gửi `{"query": ""}` | HTTP `400`, lỗi rỗng | HTTP `400`: `Truy van GraphQL khong duoc rong.` | Nấc 1 kiểm tra `string.IsNullOrWhiteSpace(query)` |
| 4 | Viết sai chữ hoa `Title` trong `{ assignments { Title } }` | HTTP `400`, báo `Title` không hỗ trợ | HTTP `400`: `Truong khong ho tro: Title.` | Kiểm tra tên trường phân biệt chữ hoa/chữ thường (`StringComparer.Ordinal`) |
| 5 | Truy vấn lồng `{ assignments { title submissions { status } } }` | HTTP `400`, báo sai cú pháp | HTTP `400`: `Truy van can co dang: query { assignments { id title } }.` | `ParseAssignmentFields` chỉ nhận danh sách trường phẳng trong `assignments { ... }` |
| 6 | Gửi argument `{ assignment(id: 1) { title } }` | HTTP `400`, báo sai cú pháp | HTTP `400`: `Truy van can co dang: query { assignments { id title } }.` | Bộ thực thi tối giản chưa hỗ trợ root field `assignment(id: ...)` |
| 7 | Lặp trường `{ assignments { id id title } }` | HTTP `200`, JSON chỉ chứa 1 khóa `id` | HTTP `200`, **146 byte**, mỗi item chỉ có 1 khóa `"id"` và `"title"` | `ParseAssignmentFields` dùng `.Distinct(StringComparer.Ordinal)` và `Dictionary` không trùng khóa |
| 8 | Thiếu header `Content-Type: application/json` | HTTP `415` | HTTP `415` | ASP.NET Core parameter binding yêu cầu `application/json` |
| 9 | Gửi `{"q": "..."}` (sai tên khóa JSON) | HTTP `400`, báo truy vấn rỗng | HTTP `400`: `Truy van GraphQL khong duoc rong.` | `request.Query` bị `null` khi không có khóa `query`, rơi vào Nấc 1 |

---

## 12. Bài tập cuối chương (phân biệt rõ phần triển khai thực tế và phần phân tích/thiết kế)

- **BT1 (Đã triển khai và kiểm thử trong code):** Đã bổ sung `MaxPoints` vào `record Assignment`, gán `MaxPoints: 10` cho 3 bài tập mẫu, thêm `"maxPoints"` vào `SupportedAssignmentFields` và `ShapeAssignment`. Kiểm thử thực tế qua client và `requests.http` mục 5 trả về HTTP `200` (**191 byte**).
- **BT2 (Chỉ phân tích thiết kế – CHƯA triển khai nested parser trong code):**
  - *Lưu ý:* Hiện `SimpleGraphqlExecutor` cố tình chặn `{ assignments { submissions { studentCode status } } }` với HTTP `400` (xem ca 9 trong `requests.http`).
  - *Hướng thiết kế triển khai đúng:* Thay Regex đơn giản bằng bộ phân tích cây cú pháp (chẳng hạn dùng parser AST hoặc tách nhóm lồng `submissions { ... }`), mở rộng `SupportedSubmissionFields = ["studentCode", "status"]`, viết thêm `ShapeSubmission(Submission s, IReadOnlyList<string> fields)` trả về `List<Dictionary<string, object?>>` và gắn vào nhánh `"submissions"` trong `ShapeAssignment`.
- **BT3 (Đã triển khai và đo thực tế trong `Submission.GraphqlClient`):** Gọi REST và GraphQL 10 lần liên tiếp với `{ id title }`:
  - REST (`GET /api/assignments` × 10): **6370 byte**, **2.98 ms**
  - GraphQL (`POST /graphql` × 10): **1460 byte**, **2.79 ms** (tiết kiệm **77,1%** băng thông truyền tải payload JSON).
- **BT4 (Thiết kế SDL cho bảng điều khiển giảng viên mở rộng):**
  ```graphql
  enum SubmissionStatus {
    received
    processing
    graded
  }

  type StudentSubmissionSummary {
    studentCode: String!
    status: SubmissionStatus!
    submittedAt: String!
    isLate: Boolean!
  }

  type AssignmentDashboardItem {
    id: Int!
    title: String!
    dueDate: String!
    maxPoints: Int!
    submissionCount: Int!
    gradedCount: Int!
    gradedRate: Float!
    lateStudentCodes: [String!]!
    lateSubmissions: [StudentSubmissionSummary!]!
  }

  type Query {
    lecturerDashboard: [AssignmentDashboardItem!]!
  }
  ```

---

## 13. Kết luận

Qua dự án Tuần 4 (`BookGraphql` và `GraphqlSubmissionSystem`), hệ thống đã chứng minh trực quan ưu điểm của GraphQL khi phục vụ nhiều màn hình khác nhau thông qua một endpoint `/graphql` duy nhất: dữ liệu gọn hơn **70,3%** ở truy vấn danh sách sinh viên (189 byte so với 637 byte của REST) và **77,1%** ở chuỗi 10 lần gọi (1460 byte so với 6370 byte), đồng thời kiểm soát tốt lỗi schema và lỗi kết nối ở cả phía máy chủ lẫn máy khách.
