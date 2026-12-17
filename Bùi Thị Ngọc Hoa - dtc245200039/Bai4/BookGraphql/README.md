# Phần 2: BookGraphql — Máy chủ & Máy khách GraphQL tối giản (Mốc trước 12h)

Dự án thực hành 8 bước xây dựng điểm cuối `POST /graphql` bằng ASP.NET Core Minimal API và máy khách `HttpClient` đọc dữ liệu động qua `JsonElement` (không phụ thuộc gói NuGet bên ngoài).

## 1. Cấu trúc thư mục

```text
BookGraphql/
├── BookGraphql.slnx
├── requests.http               # 9 ca kiểm thử HTTP & Phá thử
├── README.md
└── src/
    ├── BookGraphql.Api/        # Máy chủ GraphQL lắng nghe cổng 5200
    │   └── Program.cs
    └── BookGraphql.Client/     # Máy khách Console gửi 3 truy vấn
        └── Program.cs
```

## 2. Hướng dẫn chạy

**Terminal 1 — Chạy máy chủ (`BookGraphql.Api`):**
```powershell
dotnet run --project src/BookGraphql.Api --urls http://localhost:5200
```

**Terminal 2 — Chạy máy khách (`BookGraphql.Client`):**
```powershell
dotnet run --project src/BookGraphql.Client -- http://localhost:5200
```

## 3. Kết quả chạy

Cùng gửi tới một điểm cuối duy nhất `POST /graphql`, 3 truy vấn cho ra 3 kết quả khác nhau:
1. **Truy vấn rút gọn (`id`, `title`)**: Mỗi cuốn sách trong JSON chỉ có đúng 2 khóa.
2. **Truy vấn đầy đủ (`id`, `title`, `author`, `year`, `genre`)**: Mỗi cuốn sách có đủ 5 khóa.
3. **Truy vấn lỗi (`price`)**: Dừng ở bước kiểm tra lược đồ, trả mã `400 Bad Request` kèm thông báo lỗi rõ ràng; máy khách kiểm tra `IsSuccessStatusCode` và `Errors` trước khi đọc `Data`.

```text
Truy van rut gon - chi can id va title
--------------------------------------
{
  "books": [
    { "id": 1, "title": "C# in Depth" },
    { "id": 2, "title": "Designing Data-Intensive Applications" },
    { "id": 3, "title": "Clean Architecture" },
    { "id": 4, "title": "Building Microservices" },
    { "id": 5, "title": "ASP.NET Core in Action" }
  ]
}

Truy van day du - tat ca cac truong
-----------------------------------
{
  "books": [
    { "id": 1, "title": "C# in Depth", "author": "Jon Skeet", "year": 2019, "genre": "Programming" },
    ...
  ]
}

Truy van loi - yeu cau truong khong ho tro
------------------------------------------
Loi 400: Truong khong ho tro: price. Cac truong ho tro: id, title, author, year, genre
```

## 4. Luyện tập PI 4.2: Viết 3 truy vấn A, B, C cho `BookGraphql` mở rộng

Cho lược đồ mở rộng:
```graphql
type Book {
  id: ID!
  title: String!
  author: String!
  year: Int
  genre: String
}
type Query {
  books(genre: String): [Book!]!
  book(id: ID!): Book
}
type Mutation {
  addBook(title: String!, author: String!): Book!
}
```

### Câu A — Màn hình "Kệ sách Web" trên điện thoại (chỉ lấy tên sách thể loại Web)
```graphql
query {
  books(genre: "Web") {
    title
  }
}
```

### Câu B — Màn hình chi tiết cuốn sách theo `id` người dùng nhập (dùng `variable`)
```graphql
query ChiTiet($id: ID!) {
  book(id: $id) {
    title
    author
    year
  }
}
```
Thân biến gửi kèm trong JSON:
```json
{
  "variables": { "id": "3" }
}
```

### Câu C — Nút "Thêm sách": thêm `"Clean Architecture"` của `"Robert C. Martin"`, nhận lại `id` và `title`
```graphql
mutation {
  addBook(
    title: "Clean Architecture",
    author: "Robert C. Martin"
  ) {
    id
    title
  }
}
```

## 5. Bảng Phá thử `BookGraphql` (Dự đoán trước → Chạy thật → Giải thích)

| # | Thao tác | Dự đoán của em | Kết quả thật (đã chạy trên cổng 5200) | Giải thích |
|---|---|---|---|---|
| 1 | Truy vấn `{ books { Title } }` | `400 Bad Request` vì tên trường phân biệt hoa thường (`Title` khác `title`) | `400 Bad Request` — `{"data":null,"errors":["Truong khong ho tro: Title. Cac truong ho tro: id, title, author, year, genre"]}` | `HashSet` dùng `StringComparer.Ordinal` nên `"Title"` bị từ chối ở nấc kiểm tra lược đồ. |
| 2 | `{ book(id: 3) { title } }` | `400 Bad Request` vì Regex chỉ tìm mẫu `books { ... }` không có tham số | `400 Bad Request` — `{"data":null,"errors":["Truy van can co dang: query { books { id title } }."]}` | Bản tối giản chưa cài đặt phân tích cú pháp cho `argument`. |
| 3 | Thân `{ "query": "" }` | `400 Bad Request` do chuỗi truy vấn rỗng | `400 Bad Request` — `{"data":null,"errors":["Truy van GraphQL khong duoc rong."]}` | Chặn ngay tại nấc 1 (`string.IsNullOrWhiteSpace`) của `ExecuteQuery`. |
| 4 | `GET /graphql` | `405 Method Not Allowed` vì máy chủ chỉ đăng ký `POST` | `405 Method Not Allowed` | Chỉ ánh xạ `app.MapPost("/graphql", ...)`, không ánh xạ `MapGet`. |
| 5 | Bỏ header `Content-Type` | `415 Unsupported Media Type` | `415 Unsupported Media Type` | Model binding của ASP.NET Core cần `Content-Type: application/json` để đọc thân JSON vào record. |
| 6 | Tắt máy chủ rồi chạy máy khách | Máy khách bắt `HttpRequestException`, in lỗi kết nối và kết thúc an toàn (không sập) | `Loi ket noi may chu: No connection could be made because the target machine actively refused it. (localhost:5200)` | Máy chủ và máy khách là hai tiến trình phân tán độc lập; khối `try/catch` xử lý lỗi mạng an toàn. |

