# BÀI 4 – BOOKGRAPHQL (GRAPHQL TỐI GIẢN BẰNG C#/.NET 10)

## 1. Giới thiệu bài thực hành

Bài thực hành xây dựng một máy chủ GraphQL tối giản (`BookGraphql.Api`) và ứng dụng Console Client (`BookGraphql.Client`) bằng C# và .NET 10 mà **không sử dụng thư viện GraphQL bên ngoài**. Thay vào đó, máy chủ tự phân tích cú pháp truy vấn `books { ... }` bằng `Regex`, kiểm tra hợp lệ 4 nấc trong `ExecuteQuery`, và lọc đúng các trường được yêu cầu qua bộ phân giải `ShapeBook`.

Lược đồ SDL của dịch vụ:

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

## 2. Công nghệ sử dụng

- **Ngôn ngữ:** C#
- **Nền tảng:** .NET 10 (`net10.0`)
- **Máy chủ:** ASP.NET Core Web (Minimal API) chạy tại `http://localhost:5200`
- **Máy khách:** .NET Console Application dùng `HttpClient`, `PostAsJsonAsync`, `JsonElement`, `JsonSerializer`
- **Phân tích truy vấn:** `System.Text.RegularExpressions.Regex`

## 3. Cấu trúc thư mục

```text
BookGraphql/
├── BookGraphql.slnx
├── .gitignore
├── requests.http
├── README.md
└── src/
    ├── BookGraphql.Api/
    │   ├── Properties/
    │   │   └── launchSettings.json
    │   ├── appsettings.Development.json
    │   ├── appsettings.json
    │   ├── BookGraphql.Api.csproj
    │   └── Program.cs
    └── BookGraphql.Client/
        ├── BookGraphql.Client.csproj
        └── Program.cs
```

## 4. Hướng dẫn build và chạy

### Build toàn bộ solution

```powershell
cd BookGraphql
dotnet build BookGraphql.slnx
```

### Chạy máy chủ API (`http://localhost:5200`)

```powershell
dotnet run --project BookGraphql/src/BookGraphql.Api/BookGraphql.Api.csproj
```

### Chạy Console Client (mở terminal thứ hai khi API đang chạy)

```powershell
dotnet run --project BookGraphql/src/BookGraphql.Client/BookGraphql.Client.csproj
```

## 5. Các truy vấn mẫu

- **Kiểm tra dịch vụ:** `GET http://localhost:5200/`
- **Truy vấn rút gọn (2 trường):**
  ```graphql
  query { books { id title } }
  ```
- **Truy vấn đầy đủ (5 trường):**
  ```graphql
  query { books { id title author year genre } }
  ```
- **Truy vấn lỗi (trường không hỗ trợ `price`):**
  ```graphql
  query { books { id title price } }
  ```

## 6. Kết quả chạy thực tế

### Kết quả chạy `BookGraphql.Client`

```text
=== 1. Truy van rut gon (id, title) ===
Query: query { books { id title } }
HTTP 200 (OK)
Data:
{
  "books": [
    {
      "id": 1,
      "title": "C# in Depth"
    },
    {
      "id": 2,
      "title": "Clean Code"
    },
    {
      "id": 3,
      "title": "Designing Data-Intensive Applications"
    },
    {
      "id": 4,
      "title": "Domain-Driven Design"
    },
    {
      "id": 5,
      "title": "ASP.NET Core in Action"
    }
  ]
}

=== 2. Truy van day du (id, title, author, year, genre) ===
Query: query { books { id title author year genre } }
HTTP 200 (OK)
Data:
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
      "title": "Clean Code",
      "author": "Robert C. Martin",
      "year": 2008,
      "genre": "Software Engineering"
    },
    {
      "id": 3,
      "title": "Designing Data-Intensive Applications",
      "author": "Martin Kleppmann",
      "year": 2017,
      "genre": "Distributed Systems"
    },
    {
      "id": 4,
      "title": "Domain-Driven Design",
      "author": "Eric Evans",
      "year": 2003,
      "genre": "Architecture"
    },
    {
      "id": 5,
      "title": "ASP.NET Core in Action",
      "author": "Andrew Lock",
      "year": 2023,
      "genre": "Web Development"
    }
  ]
}

=== 3. Truy van loi (truong price khong ton tai) ===
Query: query { books { id title price } }
HTTP 400 (BadRequest)
Errors:
[
  {
    "message": "Truong khong ho tro: price."
  }
]
```

## 7. Bảng kiểm thử phá thử (`requests.http`)

| STT | Thao tác / Truy vấn | Kết quả dự đoán | Kết quả thực tế | Giải thích |
| --- | --- | --- | --- | --- |
| 1 | `GET /` | HTTP 200, JSON giới thiệu `BookGraphqlApi` và `/graphql` | `200`: `{"service":"BookGraphqlApi","graphqlEndpoint":"/graphql"}` | Endpoint gốc trả về đúng metadata của dịch vụ. |
| 2 | `POST /graphql` với `query { books { id title } }` | HTTP 200, mỗi sách chỉ có `id`, `title` | `200`: `{"data":{"books":[{"id":1,"title":"C# in Depth"}, ...]}}` | `ParseBookFields` tách được `["id","title"]`, `ShapeBook` chỉ trả đúng 2 trường được hỏi. |
| 3 | `POST /graphql` với `query { books { id title author year genre } }` | HTTP 200, mỗi sách có đủ 5 trường | `200`: trả về đủ 5 trường cho cả 5 cuốn sách | Tất cả 5 trường đều nằm trong danh sách cho phép nên trả đủ dữ liệu. |
| 4 | `POST /graphql` với `query { books { id title price } }` | HTTP 400, thông báo `Truong khong ho tro: price.` | `400`: `{"errors":[{"message":"Truong khong ho tro: price."}]}` | Nấc 3 trong `ExecuteQuery` phát hiện `price` không thuộc 5 trường hợp lệ và chặn lại. |
| 5 | `POST /graphql` với `{"query": ""}` | HTTP 400, lỗi query rỗng | `400`: `{"errors":[{"message":"Query khong duoc de trong."}]}` | Nấc 1 trong `ExecuteQuery` kiểm tra `string.IsNullOrWhiteSpace(query)` trước khi phân tích. |
| 6 | `POST /graphql` với `query { authors { id name } }` | HTTP 400, lỗi sai định dạng | `400`: `{"errors":[{"message":"Truy van khong hop le. Dung dinh dang: query { books { id title ... } }."}]}` | Nấc 2 kiểm tra `ParseBookFields` không khớp mẫu `books { ... }` nên trả 400. |
| 7 | `POST /graphql` với `query { books { Id Title } }` | HTTP 400, từ chối trường sai chữ hoa/thường | `400`: `{"errors":[{"message":"Truong khong ho tro: Id, Title."}]}` | GraphQL phân biệt chữ hoa/thường và SDL chỉ định nghĩa camelCase (`id`, `title`), nên `Id`, `Title` bị từ chối ở Nấc 3. |
| 8 | `POST /graphql` với `query { books { id id title title } }` | HTTP 200, loại bỏ trường trùng, trả `id` và `title` | `200`: `{"data":{"books":[{"id":1,"title":"C# in Depth"}, ...]}}` | `ParseBookFields` dùng `.Distinct()` nên các trường trùng được gộp còn 1 lần duy nhất trước khi gọi `ShapeBook`. |


## 8. PI 4.2 – Viết 3 truy vấn A, B, C cho `BookGraphql` mở rộng

> **Lưu ý:** Vì file `Bai4_REST-va-GraphQL.pdf` không có sẵn trong workspace, lược đồ mở rộng dưới đây trình bày theo chuẩn GraphQL (bổ sung tham số lọc, kiểu `Author` và danh sách `Review`) để minh họa 3 dạng truy vấn A, B, C. Khi chép tay nộp bài, hãy đối chiếu lại tên trường nếu slide PDF có quy ước tên khác.

Giả sử lược đồ `BookGraphql` mở rộng:

```graphql
type Author {
    id: ID!
    name: String!
    country: String
}

type Review {
    id: ID!
    reviewer: String!
    rating: Int!
    comment: String
}

type Book {
    id: ID!
    title: String!
    year: Int
    genre: String
    author: Author!
    reviews: [Review!]!
}

type Query {
    books(genre: String): [Book!]!
    book(id: ID!): Book
}
```

### Truy vấn A – Lấy thông tin một cuốn sách theo tham số `id` (Argument + chọn trường rút gọn)

```graphql
query {
    book(id: 1) {
        id
        title
        year
    }
}
```

- **Mục đích:** Lấy đúng 1 cuốn sách có `id = 1` và chỉ lấy 3 trường cần thiết (`id`, `title`, `year`), tránh lấy dư `genre`, `author`, `reviews`.

### Truy vấn B – Lấy danh sách sách theo thể loại kèm thông tin lồng `author` (Filter + Nested Object)

```graphql
query {
    books(genre: "Programming") {
        id
        title
        author {
            name
            country
        }
    }
}
```

- **Mục đích:** Lọc sách thuộc thể loại `"Programming"` và truy vấn lồng sang đối tượng `Author` để lấy `name`, `country` trong 1 request duy nhất thay vì phải gọi N+1 request REST.

### Truy vấn C – Lấy chi tiết sách kèm cả `author` và danh sách đánh giá `reviews` (Multi-level Nested Query)

```graphql
query {
    book(id: 1) {
        title
        genre
        author {
            name
        }
        reviews {
            reviewer
            rating
            comment
        }
    }
}
```

- **Mục đích:** Trong cùng 1 lượt gọi `/graphql`, gom đủ dữ liệu cho màn hình chi tiết sách (tiêu đề, thể loại, tên tác giả và danh sách đánh giá).
