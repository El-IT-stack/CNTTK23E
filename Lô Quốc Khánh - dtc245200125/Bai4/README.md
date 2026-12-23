# BÁO CÁO BÀI TẬP 4: CÁC KIỂU API PHÍA MÁY KHÁCH — REST VÀ GRAPHQL

- **Môn học**: Phát triển ứng dụng phân tán
- **Giảng viên**: TS. Dương Thu Mây
- **Học viên thực hiện**: Lô Quốc Khánh
- **Mã số sinh viên (MSSV)**: DTC245200125
- **Tên Pull Request (PR)**: `Bai4 - DTC245200125 - Lô Quốc Khánh`

---

## MỤC LỤC
1. [Phần 1: Lý thuyết — Vì sao cần GraphQL và trả lời 3 câu hỏi đầu giờ](#1-phần-1-lý-thuyết--vì-sao-cần-graphql-và-trả-lời-3-câu-hỏi-đầu-giờ)
2. [Phần 2: Thực hành cơ bản với BookGraphql (8 bước)](#2-phần-2-thực-hành-cơ-bản-với-bookgraphql-8-bước)
   - [Cấu trúc và lược đồ SDL](#cấu-trúc-và-lược-đồ-sdl)
   - [Kết quả chạy thật máy khách (3 truy vấn)](#kết-quả-chạy-thật-máy-khách-3-truy-vấn)
   - [Bảng Phá thử BookGraphql (6 dòng)](#bảng-phá-thử-bookgraphql-6-dòng)
   - [Kiểm thử BookGraphql/requests.http (8 ca)](#kiểm-thử-bookgraphqlrequestshttp-8-ca)
3. [Phần 3: Ứng dụng EduSubmit GraphQL (`GraphqlSubmissionSystem`)](#3-phần-3-ứng-dụng-edusubmit-graphql-graphqlsubmissionsystem)
   - [Thiết kế (5 câu hỏi thiết kế GraphQL)](#thiết-kế-5-câu-hỏi-thiết-kế-graphql)
   - [Giải thích kỹ thuật: Vì sao dùng `Dictionary` và `JsonElement`?](#giải-thích-kỹ-thuật-vì-sao-dùng-dictionary-và-jsonelement)
   - [Giải thích kiến trúc: REST hay GraphQL cho EduSubmit?](#giải-thích-kiến-trúc-rest-hay-graphql-cho-edusubmit)
   - [Kết quả chạy thật máy khách EduSubmit và đo byte REST vs GraphQL](#kết-quả-chạy-thật-máy-khách-edusubmit-và-đo-byte-rest-vs-graphql)
   - [Bảng Phá thử EduSubmit GraphQL (8 dòng)](#bảng-phá-thử-edusubmit-graphql-8-dòng)
   - [Kiểm thử GraphqlSubmissionSystem/requests.http (13 ca)](#kiểm-thử-graphqlsubmissionsystemrequestshttp-13-ca)
   - [Bài tập cuối chương (BT1, BT3, BT4)](#bài-tập-cuối-chương-bt1-bt3-bt4)
4. [Phần 4: Câu hỏi ôn tập và danh sách kiểm tra nghiệm thu](#4-phần-4-câu-hỏi-ôn-tập-và-danh-sách-kiểm-tra-nghiệm-thu)

---

## 1. Phần 1: Lý thuyết — Vì sao cần GraphQL và trả lời 3 câu hỏi đầu giờ

### Trả lời 3 câu hỏi đầu giờ
1. **Cùng một danh sách bài tập, điện thoại cần 2 trường, trang giảng viên cần 5 trường. Một API có phục vụ được cả hai mà không thừa, không thiếu?**
   - **Được**, nếu sử dụng GraphQL. Máy khách tự mô tả danh sách trường mình cần trong thân truy vấn gửi tới một điểm cuối duy nhất `POST /graphql`. Điện thoại chỉ hỏi `{ assignments { id title } }`, trang giảng viên hỏi `{ assignments { id title dueDate isOpen submissionCount } }`. Hình dạng JSON trả về khớp đúng với truy vấn, không thừa và không thiếu trường nào.
2. **Màn hình chi tiết lượt nộp cần dữ liệu từ 4 tài nguyên. Phải gọi máy chủ mấy lần?**
   - Với **REST thuần**: phải gọi **4 lượt đi–về (round trip)** riêng biệt (`/api/assignments/2`, `/api/users/SV001`, `/api/submissions/{id}`, `/api/submissions/{id}/result`) rồi máy khách tự ghép dữ liệu. Nếu mỗi lượt mất 100 ms và gọi tuần tự thì tốn ~400 ms.
   - Với **GraphQL**: chỉ cần **1 lượt đi–về** bằng một truy vấn lồng (nested query), máy chủ tự chạy các bộ phân giải (resolver) để ghép dữ liệu và trả về trong một phản hồi JSON duy nhất (~100 ms).
3. **Đã có REST rồi, khi nào mới đáng thêm GraphQL? Có nên bỏ REST không?**
   - **Khi nào đáng thêm GraphQL**: khi ứng dụng có nhiều màn hình/thiết bị (web, di động), mỗi màn hình cần một tổ hợp trường khác nhau, dữ liệu có nhiều quan hệ lồng nhau hoặc cần tiết kiệm băng thông di động.
   - **Không nên bỏ REST**: REST vẫn vượt trội cho các thao tác cốt lõi (tạo bài tập, nộp bài, tải tệp multipart, đọc trạng thái một tài nguyên cụ thể) vì có hợp đồng cố định đơn giản, mã trạng thái HTTP rõ ràng (`201 Created`), và tận dụng tốt bộ nhớ đệm HTTP nhiều tầng (`ETag`, `Cache-Control`, CDN).

### Ba hạn chế của REST trên EduSubmit
1. **Truy xuất thừa (Over-fetching)**: `GET /api/assignments` trả về toàn bộ 7 trường (gồm cả `description` dài và mảng `submissions`) trong khi màn hình danh sách điện thoại chỉ cần `id`, `title`, `isOpen`. Dữ liệu thừa tải về rồi bỏ đi gây tốn băng thông và pin.
2. **Truy xuất thiếu (Under-fetching)**: Màn hình chi tiết lượt nộp cần thông tin bài tập, sinh viên, lượt nộp và điểm nên phải gọi 4 endpoint REST khác nhau mới đủ dữ liệu hiển thị.
3. **Phình điểm cuối (Endpoint bloat)**: Để vá 2 lỗi trên cho từng màn hình mới, đội phát triển phải viết thêm các URL riêng như `/api/assignments/summary`, `/api/assignments/dashboard`, `/api/submission-detail/{id}`, `/api/v2/assignments`, làm tài liệu API phình to và máy khách phụ thuộc vào tiến độ máy chủ.

---

## 2. Phần 2: Thực hành cơ bản với BookGraphql (8 bước)

### Cấu trúc và lược đồ SDL
Solution `BookGraphql/BookGraphql.slnx` gồm 2 tiến trình độc lập:
- `src/BookGraphql.Api` (ASP.NET Core Minimal API, cổng `5200`): chứa 5 cuốn sách mẫu trong bộ nhớ, cung cấp `GET /` và điểm cuối duy nhất `POST /graphql` với `ParseBookFields` (Regex), `ExecuteQuery` (kiểm tra 4 nấc), `ShapeBook` (resolver mức đối tượng) và `GraphqlResponse` (`[JsonIgnore]` trên `HasErrors`).
- `src/BookGraphql.Client` (Console App): dùng `HttpClient` gửi 3 truy vấn (`compactQuery`, `fullQuery`, `invalidQuery`), đọc phản hồi bằng `JsonElement? Data` và `string[]? Errors`, có bắt `HttpRequestException` để không bị sập khi máy chủ tắt.

Lược đồ SDL tương ứng với `record Book(int Id, string Title, string Author, int Year, string Genre)`:
```graphql
type Book {
  id: ID!
  title: String!
  author: String!
  year: Int
  genre: String
}

type Query {
  books: [Book!]!
}
```

### Kết quả chạy thật máy khách (3 truy vấn)
Chạy máy chủ `dotnet run --project src/BookGraphql.Api --urls http://localhost:5200` và máy khách `dotnet run --project src/BookGraphql.Client -- http://localhost:5200`:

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
      "title": "ASP.NET Core in Action"
    },
    {
      "id": 5,
      "title": "Building Microservices"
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
      "title": "ASP.NET Core in Action",
      "author": "Andrew Lock",
      "year": 2023,
      "genre": "Web"
    },
    {
      "id": 5,
      "title": "Building Microservices",
      "author": "Sam Newman",
      "year": 2021,
      "genre": "Distributed Systems"
    }
  ]
}

Truy van loi - yeu cau truong khong ho tro
------------------------------------------
Loi 400: Truong khong ho tro: price. Cac truong ho tro: id, title, author, year, genre
```

### Bảng Phá thử BookGraphql (6 dòng)

| Thao tác | Dự đoán của em | Kết quả thật (đã chạy) | Giải thích |
| :--- | :--- | :--- | :--- |
| Truy vấn `{ books { Title } }` | Lỗi `400` vì sai chữ hoa `Title` | `400` `{"data":null,"errors":["Truong khong ho tro: Title. Cac truong ho tro: id, title, author, year, genre"]}` | Tập `supportedFields` dùng `StringComparer.Ordinal` nên phân biệt hoa/thường chính xác từng ký tự. |
| Truy vấn `{ book(id: 3) { title } }` | Lỗi `400` vì không khớp mẫu `books { ... }` | `400` `{"data":null,"errors":["Truy van can co dang: query { books { id title } }."]}` | Bản học tập dùng Regex đơn giản cho `books { ... }`, chưa hỗ trợ truy vấn đơn lẻ có argument. |
| Thân `{ "query": "" }` | Lỗi `400` từ chối truy vấn rỗng | `400` `{"data":null,"errors":["Truy van GraphQL khong duoc rong."]}` | Bị chặn ngay ở nấc 1 (`string.IsNullOrWhiteSpace(query)`) trong `ExecuteQuery`. |
| Gửi `GET /graphql` | Lỗi `405 Method Not Allowed` | `405 Method Not Allowed` | Máy chủ chỉ ánh xạ `app.MapPost("/graphql", ...)`, không có handler cho `GET /graphql`. |
| Bỏ header `Content-Type` khi `POST /graphql` | Lỗi `415 Unsupported Media Type` | `415 Unsupported Media Type` | Minimal API model binding `(GraphqlRequest request)` yêu cầu `Content-Type: application/json`. |
| Tắt máy chủ rồi chạy `BookGraphql.Client` | Máy khách báo lỗi kết nối mạng | In `Loi ket noi: No connection could be made because the target machine actively refused it. (localhost:5200)` và thoát êm | Hai tiến trình độc lập; máy khách bắt `HttpRequestException` nên không bị văng ngoại lệ. |

### Kiểm thử `BookGraphql/requests.http` (8 ca)
Đã kiểm thử toàn bộ 8 ca trong `BookGraphql/requests.http`:
1. `GET /` → `200 OK` (`{"service":"BookGraphqlApi","graphqlEndpoint":"/graphql"}`)
2. `POST /graphql` với `query { books { id title } }` → `200 OK` (mỗi phần tử chỉ có 2 trường)
3. `POST /graphql` với `query { books { id title author year genre } }` → `200 OK` (đủ 5 trường)
4. `POST /graphql` với `query { books { id price } }` → `400 Bad Request` (`Truong khong ho tro: price...`)
5. `POST /graphql` với `"query": ""` → `400 Bad Request` (`Truy van GraphQL khong duoc rong.`)
6. `POST /graphql` với `query { books { Title } }` → `400 Bad Request` (`Truong khong ho tro: Title...`)
7. `GET /graphql` → `405 Method Not Allowed`
8. `POST /graphql` thiếu `Content-Type` → `415 Unsupported Media Type`

---

## 3. Phần 3: Ứng dụng EduSubmit GraphQL (`GraphqlSubmissionSystem`)

### Thiết kế (5 câu hỏi thiết kế GraphQL)
1. **Màn hình cần trường nào?**
   - Màn hình danh sách cho sinh viên: `id`, `title`, `isOpen`.
   - Màn hình bảng điều khiển cho giảng viên: `id`, `title`, `dueDate`, `submissionCount` (và mở rộng BT1 thêm `maxPoints`).
2. **Kiểu và quan hệ là gì?**
   - `Assignment { id, title, description, dueDate, isOpen, submissionCount, maxPoints }`; mỗi `Assignment` chứa danh sách nhiều `Submission(studentCode, status)`.
3. **Điểm vào ở đâu?**
   - `Query.assignments` qua một điểm cuối duy nhất `POST /graphql` (ngoài ra API cung cấp `GET /api/assignments` để đo so sánh kích thước payload với REST).
4. **Resolver lấy dữ liệu từ đâu?**
   - `id`, `title`, `description`, `isOpen`, `maxPoints` đọc trực tiếp từ thuộc tính của `Assignment`.
   - `dueDate` định dạng `DateOnly.ToString("yyyy-MM-dd")`.
   - `submissionCount` là **trường tính ra** bằng `assignment.Submissions.Count` ngay tại máy chủ, máy khách không phải tải toàn bộ mảng `submissions` về tự đếm.
5. **Lỗi và giới hạn?**
   - Truy vấn rỗng, sai cú pháp `assignments { ... }`, hoặc chứa trường ngoài danh sách `SupportedAssignmentFields` (phân biệt hoa/thường) → trả HTTP `400 Bad Request` kèm `{ "data": null, "errors": [...] }`.
   - Hợp lệ → trả HTTP `200 OK` kèm `{ "data": { "assignments": [...] }, "errors": null }`.

### Giải thích kỹ thuật: Vì sao dùng `Dictionary` và `JsonElement`?
- **Phía máy chủ dùng `Dictionary<string, object?>`**:
  - Nếu trả trực tiếp `record Assignment`, trình tuần tự hóa JSON (`System.Text.Json`) luôn xuất ra **tất cả** thuộc tính của record (nếu gán `null` thì vẫn còn khóa `"description": null` trong JSON).
  - Trong GraphQL, trường nào không được hỏi thì **không được phép xuất hiện khóa đó trong JSON**. Dùng `Dictionary<string, object?>` và chỉ thêm đúng các khóa có trong `requestedFields` giúp máy chủ tạo ra hình dạng JSON động khớp 100% với truy vấn.
- **Phía máy khách dùng `JsonElement?`**:
  - Vì mỗi màn hình hỏi một tập trường khác nhau trên cùng một điểm cuối `POST /graphql`, hình dạng JSON trả về thay đổi theo từng truy vấn.
  - Nếu ép cứng một class/record DTO cố định phía máy khách sẽ quay lại tình trạng cứng nhắc của REST (mỗi màn hình một DTO). `JsonElement` cho phép máy khách đọc hoặc tuần tự hóa linh hoạt cấu trúc JSON động nhận về mà không cần khai báo nhiều DTO trung gian.

### Giải thích kiến trúc: REST hay GraphQL cho EduSubmit?
EduSubmit **kết hợp cả hai (và SignalR từ Bài 3)** thay vì bỏ REST:
- **REST (`/api/...`)**: dùng cho các thao tác cốt lõi có hợp đồng cố định và cần ngữ nghĩa HTTP rõ ràng như tạo bài tập, nộp bài (`POST` → `201 Created + Location`), đọc chi tiết một lượt nộp (`GET /api/submissions/{id}`), tải tệp nộp.
- **GraphQL (`POST /graphql`)**: dùng cho các màn hình đọc tổ hợp dữ liệu theo nhu cầu riêng như danh sách gọn trên điện thoại (tiết kiệm băng thông) và bảng điều khiển giảng viên (`submissionCount`, `maxPoints`, tỷ lệ chấm, sinh viên trễ hạn).
- **SignalR (`/hubs/submissions`)**: dùng để máy chủ chủ động đẩy thông báo biến động trạng thái chấm bài theo thời gian thực.

### Kết quả chạy thật máy khách EduSubmit và đo byte REST vs GraphQL
Chạy máy chủ `dotnet run --project src/Submission.GraphqlApi --urls http://localhost:5000` và máy khách `dotnet run --project src/Submission.GraphqlClient -- http://localhost:5000`:

```text
Truy van gon cho danh sach bai tap
----------------------------------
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

Truy van cho bang dieu khien giang vien
---------------------------------------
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

Truy van BT1 - them truong maxPoints
------------------------------------
{
  "assignments": [
    {
      "id": 1,
      "title": "Bai tap REST API",
      "maxPoints": 10
    },
    {
      "id": 2,
      "title": "Bai tap SignalR",
      "maxPoints": 10
    },
    {
      "id": 3,
      "title": "Bai tap GraphQL",
      "maxPoints": 15
    }
  ]
}

Truy van loi - truong khong ho tro
----------------------------------
Loi 400: Truong khong ho tro: score. Cac truong ho tro: id, title, description, dueDate, isOpen, submissionCount, maxPoints

So sanh kich thuoc phan hoi cho man hinh danh sach
--------------------------------------------------
REST    GET  /api/assignments : 631 byte (du moi truong)
GraphQL POST /graphql         : 189 byte (id, title, isOpen)
Tiet kiem: 70,0%
```

*Nhận xét:* Chỉ với 3 bài tập mẫu, GraphQL giảm kích thước phản hồi từ **631 byte** xuống **189 byte** (tiết kiệm **70,0%**). Trong hệ thống thực tế có hàng chục bài tập và hàng trăm lượt nộp trong mảng `submissions`, mức tiết kiệm băng thông còn lớn hơn gấp nhiều lần.

### Bảng Phá thử EduSubmit GraphQL (8 dòng)

| Thao tác (`requests.http`) | Dự đoán của em | Kết quả thật (đã chạy) | Giải thích |
| :--- | :--- | :--- | :--- |
| `{ assignments { Title } }` | `400` báo không hỗ trợ `Title` | `400` `{"data":null,"errors":["Truong khong ho tro: Title. Cac truong ho tro: ..."]}` | So sánh tập trường hỗ trợ bằng `StringComparer.Ordinal` phân biệt hoa/thường. |
| `{ assignments { title submissions { status } } }` | `400` báo sai định dạng truy vấn | `400` `{"data":null,"errors":["Truy van can co dang: query { assignments { id title } }."]}` | Regex đơn giản chỉ bắt 1 cặp ngoặc nhọn `{ ... }`, chưa hỗ trợ truy vấn lồng (BT2). |
| `{ assignments { id id title } }` | `200` nhưng `id` chỉ xuất hiện 1 lần | `200` `{"data":{"assignments":[{"id":1,"title":"Bai tap REST API"}, ...]},"errors":null}` | Hàm `ParseAssignmentFields` gọi `.Distinct(StringComparer.Ordinal)` loại bỏ tên trường lặp. |
| `POST /graphql` thiếu `Content-Type` | `415 Unsupported Media Type` | `415 Unsupported Media Type` | ASP.NET Core từ chối đọc thân JSON nếu không có `Content-Type: application/json`. |
| `GET /graphql` | `405 Method Not Allowed` | `405 Method Not Allowed` | Chỉ đăng ký `app.MapPost("/graphql", ...)`, không ánh xạ phương thức GET. |
| Thân `{"q": "query { assignments { id } }"}` | `400` báo truy vấn rỗng | `400` `{"data":null,"errors":["Truy van GraphQL khong duoc rong."]}` | Model binding tìm khóa `"query"`; sai tên khóa thành `"q"` khiến `request.Query` là `null`. |
| Truy vấn `""` (chuỗi rỗng) | `400` báo không được rỗng | `400` `{"data":null,"errors":["Truy van GraphQL khong duoc rong."]}` | Bị chặn ở bước kiểm tra đầu tiên trong `SimpleGraphqlExecutor.Execute`. |
| Tắt máy chủ rồi chạy `Submission.GraphqlClient` | Máy khách không sập, in lỗi kết nối | In `Loi ket noi: No connection could be made... (localhost:5000)` cho từng bước | Máy khách bọc `try/catch (HttpRequestException)` ở tất cả hàm gọi HTTP. |

### Kiểm thử `GraphqlSubmissionSystem/requests.http` (13 ca)
Tệp `GraphqlSubmissionSystem/requests.http` gồm 13 ca đã chạy kiểm thử đầy đủ:
1. `GET /` → `200 OK` (thông tin dịch vụ)
2. `GET /api/assignments` → `200 OK` (dữ liệu REST đầy đủ 631 byte)
3. `POST /graphql` (danh sách SV: `id title isOpen`) → `200 OK` (189 byte)
4. `POST /graphql` (bảng điều khiển GV: `id title dueDate submissionCount`) → `200 OK`
5. `POST /graphql` (BT1: `id title maxPoints`) → `200 OK`
6. `POST /graphql` (trường lạ `score`) → `400 Bad Request`
7. `POST /graphql` (truy vấn rỗng `""`) → `400 Bad Request`
8. `POST /graphql` (sai hoa thường `Title`) → `400 Bad Request`
9. `POST /graphql` (thiếu `Content-Type`) → `415 Unsupported Media Type`
10. `GET /graphql` → `405 Method Not Allowed`
11. `POST /graphql` (truy vấn lồng `submissions { status }`) → `400 Bad Request`
12. `POST /graphql` (trùng trường `id id title`) → `200 OK` (`id` chỉ trả 1 lần)
13. `POST /graphql` (sai khóa JSON `"q"`) → `400 Bad Request`

---

### Bài tập cuối chương (BT1, BT3, BT4)

#### BT1 · Thêm trường `maxPoints` (Đã cài đặt & chạy thật)
- Thêm `int MaxPoints` vào `record Assignment` và dữ liệu mẫu (`10`, `10`, `15`).
- Bổ sung `"maxPoints"` vào `SupportedAssignmentFields` và nhánh `"maxPoints" => assignment.MaxPoints` trong `ShapeAssignment`.
- Kiểm chứng qua cả `Submission.GraphqlClient` lẫn ca 5 trong `requests.http` → trả về `200 OK` với đúng 3 trường `{ "id", "title", "maxPoints" }`.

#### BT3 · Đo hiệu năng 10 lần gọi `(id, title)` (Số đo thật trên cùng máy)
Kết quả chạy thực tế từ `Submission.GraphqlClient` (`Benchmark10CallsAsync`):

| Phương thức (10 lần gọi) | Tổng byte nhận về | Thời gian thực thi |
| :--- | :---: | :---: |
| `REST GET /api/assignments` | **6 310 byte** | **23,14 ms** |
| `GraphQL POST /graphql` | **1 460 byte** | **31,92 ms** |

*Phân tích:*
- **Kích thước dữ liệu**: GraphQL nhỏ hơn **4,32 lần** (`1 460` so với `6 310` byte) vì loại bỏ hoàn toàn `description`, `dueDate`, `isOpen`, `maxPoints` và mảng `submissions`.
- **Thời gian trên localhost**: Thời gian gần tương đương, GraphQL nhỉnh hơn một chút (~8,8 ms cho 10 lần) vì chạy trên cùng máy không có độ trễ mạng trong khi máy chủ tốn thêm chi phí Regex parse truy vấn và dựng `Dictionary`. Khi chạy qua mạng di động chậm hoặc payload lớn, lợi thế giảm 70–80% byte của GraphQL sẽ rút ngắn đáng kể thời gian tải thực tế.

#### BT4 · Thiết kế lược đồ SDL cho bảng điều khiển giảng viên
```graphql
type Assignment {
  id: ID!
  title: String!
  dueDate: String!
  submissionCount: Int!
  gradedRate: Float!         # tỉ lệ bài đã chấm (0..1)
  lateStudents: [Student!]!  # danh sách sinh viên nộp trễ hạn
}

type Student {
  code: String!
  fullName: String!
}

type Query {
  dashboard(courseId: ID!): [Assignment!]!
}
```
Truy vấn màn hình gọi trong **1 lượt đi–về**:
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

## 4. Phần 4: Câu hỏi ôn tập và danh sách kiểm tra nghiệm thu

### Trả lời nhanh câu hỏi ôn tập trọng tâm (Slide 67)
- **Giải thích `!` và `[Type!]!` trong SDL**:
  - `String!`: trường bắt buộc khác `null`.
  - `[Submission]!`: danh sách không `null` (có thể rỗng `[]`), nhưng phần tử bên trong có thể `null`.
  - `[Submission!]!`: cả danh sách lẫn từng phần tử bên trong đều không được `null`.
- **Vấn đề N+1 và cách xử lý**:
  - Khi truy vấn `assignments { title submissions { status } }`, 1 truy vấn lấy N bài tập rồi lặp N lần lấy lượt nộp cho từng bài → tổng `N + 1` truy vấn CSDL.
  - Giải quyết bằng **DataLoader** (gom nhiều khóa `AssignmentId` trong một lượt thực thi thành 1 câu lệnh `WHERE AssignmentId IN (...)`).
- **Vì sao trường không hỗ trợ trả về lỗi 400 thay vì trả hết để máy khách tự lọc?**
  - Nếu trả hết sẽ rơi lại vào lỗi **over-fetching** của REST; đồng thời lược đồ là hợp đồng chặt giúp phát hiện sớm lỗi chính tả/sai tên trường của máy khách ngay ở bước kiểm tra trước khi chạm tới dữ liệu.
- **3 chiến lược bảo vệ máy chủ GraphQL khỏi truy vấn quá sâu/nặng**:
  1. Giới hạn độ sâu truy vấn (Query Depth Limiting, ví dụ tối đa 5 cấp).
  2. Giới hạn độ phức tạp/chi phí truy vấn (Query Complexity / Cost Analysis).
  3. Giới hạn thời gian thực thi (Execution Timeout) & phân trang (Pagination) cho trường danh sách.

### Danh sách kiểm tra nghiệm thu (Checklist)
- [x] Build sạch cả 2 solution (`BookGraphql.slnx` và `GraphqlSubmissionSystem.slnx`): **0 Warning(s), 0 Error(s)**.
- [x] Không commit thư mục `bin/`, `obj/` (đã có `.gitignore`).
- [x] `BookGraphql`: đủ 8 bước, chạy 3 truy vấn (`compact`, `full`, `invalid`), `requests.http` có 8 ca, bảng Phá thử 6 dòng.
- [x] `GraphqlSubmissionSystem`: có `SimpleGraphqlExecutor.cs`, điểm cuối `/graphql` trả 2 hình dạng cho 2 màn hình + `submissionCount` + BT1 `maxPoints`, trường lạ → `400`, đo byte REST vs GraphQL, máy khách xử lý lỗi không sập.
- [x] `GraphqlSubmissionSystem/requests.http`: 13 ca kiểm thử đầy đủ (≥ 7 ca yêu cầu).
- [x] `README.md`: đầy đủ 5 câu hỏi thiết kế, giải thích `Dictionary` & `JsonElement`, kiến trúc REST + GraphQL, bảng Phá thử và BT1, BT3, BT4.
- [x] Lịch sử Git gồm ≥ 8 commit theo từng bước, chỉ sửa trong thư mục `Lô Quốc Khánh - dtc245200125/Bai4`.
