# BookGraphql — Bài 4 (Phần 2): Tự tay xây dựng máy chủ và máy khách GraphQL tối giản

## 1. Cấu trúc thư mục (`Bai4/BookGraphql`)

```text
BookGraphql/
├─ BookGraphql.slnx
├─ .gitignore
├─ requests.http
├─ README.md
├─ screenshots/
│  └─ build-result.png
└─ src/
   ├─ BookGraphql.Api/
   │  └─ Program.cs        (Cổng 5200: GET /, POST /graphql, dữ liệu mẫu 5 cuốn sách)
   └─ BookGraphql.Client/
      └─ Program.cs        (Gửi 3 truy vấn: rút gọn, đầy đủ, và lỗi trường không hỗ trợ)
```

## 2. Lược đồ SDL ↔ Record C#

| Lược đồ GraphQL (SDL) | Kiểu dữ liệu C# (`record Book`) | Ghi chú |
|---|---|---|
| `id: ID!` | `int Id` | Khóa định danh, không rỗng |
| `title: String!` | `string Title` | Tên sách, không rỗng |
| `author: String!` | `string Author` | Tác giả, không rỗng |
| `year: Int` | `int Year` | Năm xuất bản |
| `genre: String` | `string Genre` | Thể loại |
| `books: [Book!]!` | `List<Book> books` | Danh sách không rỗng, phần tử không rỗng |

## 3. Cách chạy hai tiến trình (3 truy vấn → 3 kết quả khác nhau)

**Terminal 1 — Máy chủ (`BookGraphql.Api`):**
```powershell
dotnet run --project src/BookGraphql.Api --urls http://localhost:5200
```

**Terminal 2 — Máy khách (`BookGraphql.Client`):**
```powershell
dotnet run --project src/BookGraphql.Client -- http://localhost:5200
```

Hoặc mở tệp [requests.http](requests.http) bằng tiện ích **REST Client** trong VS Code để gửi từng ca kiểm thử (9 ca).

## 4. Kết quả build đã kiểm chứng

```text
BookGraphql.Api -> D:\Bai 4\BookGraphql\src\BookGraphql.Api\bin\Debug\net10.0\BookGraphql.Api.dll
BookGraphql.Client -> D:\Bai 4\BookGraphql\src\BookGraphql.Client\bin\Debug\net10.0\BookGraphql.Client.dll

Build succeeded.
    0 Warning(s)
    0 Error(s)
```

![Kết quả dotnet build BookGraphql](screenshots/build-result.png)

> **Lưu ý môi trường:** Trên máy đang chạy kiểm thử, chính sách **Windows Application Control (`0x800711C7`)** chặn thực thi tệp `.dll`/`.exe` chưa ký số biên dịch cục bộ nên chưa thể chụp ảnh kết quả chạy runtime của tiến trình API/Client tại đây. Sau khi chạy 2 terminal trên máy/môi trường có quyền thực thi, dán ảnh màn hình Terminal 2 vào mục này.

## 5. Bảng Phá thử `BookGraphql` (6 ca — yêu cầu tối thiểu 4 dòng)

| Thao tác | Dự đoán trước | Kết quả đối chiếu (mã nguồn / Slide 41) | Giải thích |
|---|---|---|---|
| Truy vấn `{ books { Title } }` | Lỗi 400 báo trường không hỗ trợ | `400 Bad Request` — `"Truong khong ho tro: Title..."` | `supportedFields` dùng `StringComparer.Ordinal` nên phân biệt hoa–thường (`title` ≠ `Title`). |
| Truy vấn `{ book(id: 3) { title } }` | Lỗi 400 sai cú pháp truy vấn | `400 Bad Request` — `"Truy van can co dang: query { books { id title } }."` | `ParseBookFields` dùng Regex tìm `books { ... }`, bản tối giản chưa hỗ trợ `book(id: ...)`. |
| Thân `{ "query": "" }` | Lỗi 400 truy vấn rỗng | `400 Bad Request` — `"Truy van GraphQL khong duoc rong."` | Chạm nấc 1 trong `ExecuteQuery` (`string.IsNullOrWhiteSpace`). |
| `GET /graphql` | Lỗi 405 Method Not Allowed | `405 Method Not Allowed` | Máy chủ chỉ ánh xạ `app.MapPost("/graphql", ...)`. |
| Bỏ header `Content-Type` | Lỗi 415 Unsupported Media Type | `415 Unsupported Media Type` | Model binding `(GraphqlRequest request)` của ASP.NET Core yêu cầu `application/json`. |
| Tắt máy chủ rồi chạy máy khách | Máy khách báo lỗi kết nối, không sập | In `"Loi ket noi: ..."` (`HttpRequestException`) | Hai tiến trình độc lập; `BookGraphql.Client` bắt `HttpRequestException` nên thoát an toàn. |

## 6. PI 4.2 — Viết 3 truy vấn A, B, C cho `BookGraphql` mở rộng

Cho trước lược đồ mở rộng:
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

### Câu A — Màn hình "Kệ sách Web" trên điện thoại (chỉ tên sách thuộc thể loại Web)
```graphql
query {
  books(genre: "Web") {
    title
  }
}
```

### Câu B — Màn hình chi tiết (tên, tác giả, năm của cuốn có `id` do người dùng nhập, dùng variable)
```graphql
query ChiTiet($id: ID!) {
  book(id: $id) {
    title
    author
    year
  }
}
```
Kèm biến JSON (`variables`):
```json
{
  "variables": {
    "id": "3"
  }
}
```

### Câu C — Nút "Thêm sách" (thêm "Clean Architecture" của "Robert C. Martin", nhận lại `id` và `title`)
```graphql
mutation {
  addBook(title: "Clean Architecture", author: "Robert C. Martin") {
    id
    title
  }
}
```
