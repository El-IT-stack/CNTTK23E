# Bài 4 – BookGraphql

- Sinh viên: Nguyễn Công Vĩnh – dtc251200016
- Máy chủ GraphQL tối giản (ASP.NET Core Minimal API, .NET 10) và máy khách console dùng HttpClient.
- Một điểm cuối duy nhất: `POST /graphql`, thân `{ "query": "..." }`, phản hồi `{ data, errors }`.

## Cấu trúc thư mục

```
BookGraphql/
├─ BookGraphql.slnx
├─ requests.http              10 ca kiểm thử (REST Client)
├─ README.md
└─ src/
   ├─ BookGraphql.Api/        máy chủ, cổng 5200
   └─ BookGraphql.Client/     máy khách console, gửi 3 truy vấn
```

## Cách chạy

Terminal 1 – máy chủ:

```
dotnet run --project src/BookGraphql.Api --urls http://localhost:5200
```

Terminal 2 – máy khách:

```
dotnet run --project src/BookGraphql.Client -- http://localhost:5200
```

## Lược đồ (SDL)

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

## Kết quả chạy

Cùng một URL `POST /graphql`, ba truy vấn cho ba kết quả khác nhau:

```
Truy van rut gon - chi can id va title
--------------------------------------
{
  "books": [
    { "id": 1, "title": "C# in Depth" },
    { "id": 2, "title": "Designing Data-Intensive Applications" },
    { "id": 3, "title": "Clean Code" },
    { "id": 4, "title": "Eloquent JavaScript" },
    { "id": 5, "title": "Learning Web Design" }
  ]
}

Truy van day du - tat ca cac truong
-----------------------------------
{
  "books": [
    { "id": 1, "title": "C# in Depth", "author": "Jon Skeet", "year": 2019, "genre": "Programming" },
    { "id": 2, "title": "Designing Data-Intensive Applications", "author": "Martin Kleppmann", "year": 2017, "genre": "Architecture" },
    { "id": 3, "title": "Clean Code", "author": "Robert C. Martin", "year": 2008, "genre": "Programming" },
    { "id": 4, "title": "Eloquent JavaScript", "author": "Marijn Haverbeke", "year": 2018, "genre": "Web" },
    { "id": 5, "title": "Learning Web Design", "author": "Jennifer Robbins", "year": 2018, "genre": "Web" }
  ]
}

Truy van loi - yeu cau truong khong ho tro
------------------------------------------
Loi 400: Truong khong ho tro: price. Cac truong ho tro: id, title, author, year, genre
```

- Truy vấn 1: mỗi cuốn 2 khóa. Truy vấn 2: mỗi cuốn 5 khóa. Truy vấn 3: không có data, chỉ có lỗi 400.

## Các ca trong requests.http

| Ca | Yêu cầu | Kết quả |
|---|---|---|
| 1 | `GET /` | 200, `{ service, graphqlEndpoint }` |
| 2 | `{ books { id title } }` | 200, mỗi cuốn 2 khóa |
| 3 | `{ books { id id title } }` | 200, trường trùng bị bỏ (Distinct) |
| 4 | `{ books { id price } }` | 400, trường không hỗ trợ: price |
| 5 | `"query": ""` | 400, truy vấn rỗng |
| 6 | `{ books { title } }` | 200, mỗi cuốn 1 khóa |
| 7 | `{ books { Title } }` | 400, trường không hỗ trợ: Title |
| 8 | `{ book(id: 3) { title } }` | 400, truy vấn cần có dạng books { ... } |
| 9 | `GET /graphql` | 405 Method Not Allowed |
| 10 | POST thiếu `Content-Type` | 415 Unsupported Media Type |

## Phá thử

| Thao tác | Dự đoán của em | Kết quả thật | Giải thích |
|---|---|---|---|
| Truy vấn `{ books { Title } }` | 200, vì em tưởng server không phân biệt hoa thường (Title = title) | 400 "Truong khong ho tro: Title" | Tên trường phân biệt hoa thường (`StringComparer.Ordinal`), nấc 3 chặn |
| Truy vấn `{ book(id: 3) { title } }` | 200, vì em tưởng server hiểu id: 3 và trả cuốn Clean Code | 400 "Truy van can co dang…" | Bản tối giản chưa hỗ trợ argument; Regex không tìm thấy `books {`, nấc 2 chặn |
| `GET /graphql` | 404, vì em tưởng không có đường GET /graphql | 405 Method Not Allowed, `Allow: POST` | Chỉ ánh xạ `MapPost`; yêu cầu không vào tới hàm xử lý |
| POST thiếu header `Content-Type` | 415, giống lỗi Content-Type hồi Bài 2 | 415 Unsupported Media Type | Model binding cần `application/json` mới đọc được thân thành `GraphqlRequest` (giống Bài 2) |

## Giải thích thiết kế

- **Vì sao máy chủ dùng `Dictionary<string, object?>`:** `record Book` có cố định 5 trường nên JSON luôn ra đủ 5 khóa. `Dictionary` chỉ có khóa nào được đặt vào, nên hình dạng JSON khớp đúng với các trường mà truy vấn hỏi (`ShapeBook`).
- **Vì sao máy khách dùng `JsonElement`:** hình dạng `data` do truy vấn quyết định (lúc 2 khóa, lúc 5 khóa), nên máy khách không dùng được một lớp cố định; `JsonElement` chứa được JSON bất kỳ.