# BookGraphql — Thực hành Bài 4 (Phần 2: GraphQL cơ bản)

## 1. Cấu trúc thư mục

```text
BookGraphql/
├─ BookGraphql.slnx
├─ requests.http
├─ README.md
└─ src/
   ├─ BookGraphql.Api/       (máy chủ ASP.NET Core, cổng 5200)
   └─ BookGraphql.Client/    (máy khách console dùng HttpClient)
```

## 2. Lược đồ SDL và ánh xạ `record Book`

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

Ánh xạ sang C# trong [Program.cs](src/BookGraphql.Api/Program.cs):

```csharp
record Book(int Id, string Title, string Author, int Year, string Genre);
```

- `id: ID!` <-> `int Id`
- `title: String!` <-> `string Title`
- `author: String!` <-> `string Author`
- `year: Int` <-> `int Year`
- `genre: String` <-> `string Genre`

## 3. Cách chạy

**Terminal 1 — Máy chủ:**

```powershell
cd BookGraphql
dotnet run --project src/BookGraphql.Api --urls http://localhost:5200
```

**Terminal 2 — Máy khách:**

```powershell
cd BookGraphql
dotnet run --project src/BookGraphql.Client -- http://localhost:5200
```

Có thể kiểm thử từng ca HTTP bằng [requests.http](requests.http) (REST Client).

## 4. Kết quả chạy thực tế

Kết quả chạy `BookGraphql.Client` kết nối tới `http://localhost:5200`:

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
      "title": "GraphQL in Action"
    },
    {
      "id": 5,
      "title": "ASP.NET Core in Action"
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
      "title": "GraphQL in Action",
      "author": "Samer Buna",
      "year": 2021,
      "genre": "Web"
    },
    {
      "id": 5,
      "title": "ASP.NET Core in Action",
      "author": "Andrew Lock",
      "year": 2023,
      "genre": "Web"
    }
  ]
}

Truy van loi - yeu cau truong khong ho tro
------------------------------------------
Loi 400: Truong khong ho tro: price. Cac truong ho tro: id, title, author, year, genre
```

## 5. Bảng Phá thử (dự đoán trước, chạy sau)

| Thao tác | Dự đoán | Kết quả thật | Giải thích |
| --- | --- | --- | --- |
| Truy vấn `{ books { Title } }` | Lỗi 400 vì sai chữ hoa/thường | `400`: `{"data":null,"errors":["Truong khong ho tro: Title. Cac truong ho tro: id, title, author, year, genre"]}` | Danh sách `supportedFields` so sánh bằng `StringComparer.Ordinal` (phân biệt hoa thường). |
| Truy vấn `{ book(id: 3) { title } }` | Lỗi 400 vì bản tối giản chưa hỗ trợ `book(...)` | `400`: `{"data":null,"errors":["Truy van can co dang: query { books { id title } }."]}` | `ParseBookFields` dùng Regex chỉ khớp mẫu `books { ... }`, chưa hỗ trợ argument hay trường gốc `book`. |
| Thân `{ "query": "" }` | Lỗi 400 vì truy vấn rỗng | `400`: `{"data":null,"errors":["Truy van GraphQL khong duoc rong."]}` | Nấc 1 của `ExecuteQuery` kiểm tra `string.IsNullOrWhiteSpace(query)`. |
| Gọi `GET /graphql` | Lỗi 405 Method Not Allowed | `405 Method Not Allowed` (thân rỗng) | Máy chủ chỉ ánh xạ `app.MapPost("/graphql", ...)`. |
| Bỏ/sai header `Content-Type` (`text/plain`) | Lỗi 415 Unsupported Media Type | `415 Unsupported Media Type` (thân rỗng) | Minimal API model binding cho `GraphqlRequest` yêu cầu `Content-Type: application/json`. |
| Tắt máy chủ rồi chạy `BookGraphql.Client` | Máy khách báo lỗi kết nối và không sập | `Loi ket noi: No connection could be made because the target machine actively refused it. (localhost:5200)` | Hai tiến trình độc lập giao tiếp qua HTTP; client bắt `HttpRequestException` nên thoát an toàn. |

## 6. Luyện tập PI 4.2 — Viết truy vấn cho BookGraphql mở rộng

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

### Câu A — Màn hình "Kệ sách Web" trên điện thoại (chỉ lấy tên sách thuộc thể loại `Web`)

```graphql
query {
  books(genre: "Web") {
    title
  }
}
```

### Câu B — Màn hình chi tiết: tên, tác giả, năm của cuốn có `id` do người dùng nhập (dùng variable)

```graphql
query ChiTiet($id: ID!) {
  book(id: $id) {
    title
    author
    year
  }
}
```

Phần `variables` gửi kèm:

```json
{
  "id": "3"
}
```

### Câu C — Nút "Thêm sách": thêm "Clean Architecture" của "Robert C. Martin", nhận lại `id` và `title`

```graphql
mutation {
  addBook(title: "Clean Architecture", author: "Robert C. Martin") {
    id
    title
  }
}
```
