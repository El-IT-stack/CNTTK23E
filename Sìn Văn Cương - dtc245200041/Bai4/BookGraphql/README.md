# BookGraphql — Phần 2: Kỹ thuật lập trình cơ bản với GraphQL

Dự án thực hành xây dựng máy chủ và máy khách GraphQL tối giản bằng ASP.NET Core Minimal API và `HttpClient` (không dùng thư viện GraphQL bên ngoài) để nắm rõ 5 bước xử lý: **Nhận → Phân tích cú pháp → Kiểm tra lược đồ → Phân giải → Trả về `{ data, errors }`**.

---

## 1. Cấu trúc thư mục

```text
BookGraphql/
├─ BookGraphql.slnx
├─ requests.http
├─ README.md
├─ images/
│  ├─ 01-build-solution.png
│  ├─ 02-api-get-root.png
│  ├─ 03-graphql-queries.png
│  ├─ 04-client-3-queries.png
│  └─ 05-pha-thu.png
└─ src/
   ├─ BookGraphql.Api/       (máy chủ Minimal API, cổng 5200)
   └─ BookGraphql.Client/    (máy khách console dùng HttpClient)
```

---

## 2. Lược đồ SDL và ánh xạ kiểu dữ liệu C# (Bước 2)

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

Ánh xạ sang `record Book` trong `src/BookGraphql.Api/Program.cs` (5 cuốn sách mẫu trong bộ nhớ):

| Trường SDL | Thuộc tính C# | Ghi chú |
| :--- | :--- | :--- |
| `id: ID!` | `int Id` | Khóa định danh |
| `title: String!` | `string Title` | Tên sách |
| `author: String!` | `string Author` | Tác giả |
| `year: Int` | `int Year` | Năm xuất bản |
| `genre: String` | `string Genre` | Thể loại |
| `books: [Book!]!` | `List<Book> books` | Danh sách sách trong bộ nhớ |

---

## 3. Kết quả chạy từng phần & minh chứng

### 3.1. Bước 1 — Tạo solution và biên dịch (`dotnet build`)

Lệnh thực hiện:

```powershell
dotnet build BookGraphql.slnx
```

Kết quả: `Build succeeded. 0 Warning(s), 0 Error(s)`.

![Build BookGraphql solution](images/01-build-solution.png)

### 3.2. Bước 3 — Khởi động API và kiểm tra điểm cuối `GET /`

Lệnh thực hiện:

```powershell
dotnet run --project src/BookGraphql.Api --urls http://localhost:5200
curl.exe -i -s http://localhost:5200/
```

Kết quả: `HTTP/1.1 200 OK` trả về `{"service":"BookGraphqlApi","graphqlEndpoint":"/graphql"}`.

![Khởi động API và GET /](images/02-api-get-root.png)

### 3.3. Bước 4–7 — Kiểm thử `POST /graphql` với `requests.http` (Ca 2–5)

- **Ca 2 (`{ books { id title } }`)**: `200 OK`, mỗi phần tử chỉ trả về 2 khóa `id` và `title`.
- **Ca 3 (`{ books { id title author year genre } }`)**: `200 OK`, trả về đầy đủ 5 trường.
- **Ca 4 (`{ books { id price } }`)**: `400 Bad Request`, `errors` báo `Truong khong ho tro: price. Cac truong ho tro: id, title, author, year, genre`.
- **Ca 5 (`{ "query": "" }`)**: `400 Bad Request`, `errors` báo `Truy van GraphQL khong duoc rong.`.

![Kiểm thử POST /graphql Ca 2-5](images/03-graphql-queries.png)

### 3.4. Bước 8 — Chạy đồng thời hai tiến trình (`BookGraphql.Api` + `BookGraphql.Client`)

Lệnh thực hiện ở Terminal 2 (khi Terminal 1 đang chạy `BookGraphql.Api` trên cổng `5200`):

```powershell
dotnet run --project src/BookGraphql.Client -- http://localhost:5200
```

Kết quả: Cùng một điểm cuối `POST /graphql`, máy khách nhận được 2 hình dạng JSON khác nhau cho 2 truy vấn hợp lệ và xử lý lỗi `400` cho truy vấn trường `price` không hỗ trợ mà không bị sập.

![Chạy BookGraphql.Client với 3 truy vấn](images/04-client-3-queries.png)

---

## 4. Phá thử BookGraphql (Thí nghiệm)

| Thao tác | Dự đoán | Kết quả thật (đã chạy) | Giải thích |
| :--- | :--- | :--- | :--- |
| Truy vấn `{ books { Title } }` | Lỗi 400 do sai chữ hoa/thường | `400 Bad Request` — `"Truong khong ho tro: Title. Cac truong ho tro: id, title, author, year, genre"` | `supportedFields` dùng `StringComparer.Ordinal` nên phân biệt hoa/thường |
| Truy vấn `{ book(id: 3) { title } }` | Lỗi 400 do sai mẫu `books { ... }` | `400 Bad Request` — `"Truy van can co dang: query { books { id title } }."` | Bản tối giản dùng Regex chỉ nhận `books { ... }`, chưa hỗ trợ argument |
| Thân `{ "query": "" }` | Lỗi 400 do rỗng | `400 Bad Request` — `"Truy van GraphQL khong duoc rong."` | Bị chặn ngay ở nấc 1 của `ExecuteQuery` |
| Gọi `GET /graphql` | Lỗi 405 sai phương thức | `405 Method Not Allowed` (`Allow: POST`) | Máy chủ chỉ ánh xạ `app.MapPost("/graphql", ...)` |
| Bỏ header `Content-Type` khi `POST /graphql` | Lỗi 415 định dạng | `415 Unsupported Media Type` (`BadHttpRequestException`) | Minimal API model binding yêu cầu `Content-Type: application/json` |
| Tắt máy chủ rồi chạy `BookGraphql.Client` | Lỗi kết nối mạng | `Loi ket noi may chu: No connection could be made because the target machine actively refused it. (localhost:5200)` | Máy chủ và máy khách là hai tiến trình độc lập; Client bắt `HttpRequestException` nên không sập |

![Kết quả phá thử BookGraphql](images/05-pha-thu.png)

---

## 5. Giải thích kỹ thuật ngắn gọn

- **Vì sao API dùng `Dictionary<string, object?>` trong `ShapeBook`?** Vì hình dạng JSON trả về phụ thuộc vào danh sách trường mà máy khách yêu cầu trong truy vấn. Nếu dùng `record` hoặc DTO cố định, các trường không được hỏi vẫn xuất hiện với giá trị `null`. Dùng `Dictionary<string, object?>` giúp chỉ tuần tự hóa đúng các khóa được hỏi.
- **Vì sao Client dùng `JsonElement?` trong `GraphqlResponse`?** Vì mỗi truy vấn trả về một cấu trúc JSON khác nhau (`2` trường hoặc `5` trường), máy khách không cần khai báo nhiều DTO cố định mà có thể đọc/in trực tiếp `Data` thông qua `JsonElement`.
- **Kiểm tra 4 nấc trong `ExecuteQuery`:** (1) Kiểm tra rỗng → (2) Tách trường bằng Regex `ParseBookFields` → (3) Đối chiếu danh sách trường hợp lệ (`supportedFields`) → (4) Gọi `ShapeBook` để định hình dữ liệu trả về.
