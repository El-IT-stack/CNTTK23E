# BookGraphql (Phần 2 · Bài 4)

Ví dụ tối giản minh họa 5 bước hoạt động của máy chủ GraphQL (nhận yêu cầu `POST /graphql`, phân tích trường bằng `Regex`, kiểm tra lược đồ thu nhỏ, gọi bộ phân giải `ShapeBook`, trả `{ data, errors }`) và máy khách chọn trường bằng `HttpClient` + `JsonElement`.

## Cách chạy

Terminal 1 (máy chủ, cổng 5200):

```powershell
dotnet run --project src/BookGraphql.Api --urls http://localhost:5200
```

Terminal 2 (máy khách console):

```powershell
dotnet run --project src/BookGraphql.Client -- http://localhost:5200
```

## Kết quả chạy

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
      "title": "Learning GraphQL"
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
      "title": "Learning GraphQL",
      "author": "Eve Porcello",
      "year": 2018,
      "genre": "API"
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
Loi 400: Truong khong ho tro: price. Cac truong ho tro: id, title, author, year, genre.
```

## Phá thử BookGraphql

| Thao tác | Dự đoán | Kết quả thật | Giải thích |
| --- | --- | --- | --- |
| Truy vấn `{ books { Title } }` | 400 báo trường không hợp lệ | `400` `"Truong khong ho tro: Title. Cac truong ho tro: id, title, author, year, genre."` | Tên trường phân biệt hoa thường (`StringComparer.Ordinal`). |
| `{ book(id: 3) { title } }` | 400 báo sai định dạng truy vấn | `400` `"Truy van can co dang: query { books { id title } }."` | Bản tối giản chỉ khớp `books { ... }`, chưa hỗ trợ `book(id: ...)`. |
| Thân `{ "query": "" }` | 400 báo truy vấn rỗng | `400` `"Truy van GraphQL khong duoc rong."` | Bị chặn ngay ở nấc 1 của `ExecuteQuery`. |
| `GET /graphql` | 405 Method Not Allowed | `405 Method Not Allowed` | Máy chủ chỉ ánh xạ `MapPost("/graphql", ...)`. |
| Bỏ header `Content-Type` | 415 Unsupported Media Type | `415 Unsupported Media Type` | Model binding Minimal API yêu cầu `application/json`. |
| Tắt máy chủ rồi chạy máy khách | Lỗi kết nối, không sập | `Loi mang: ...` (bắt `HttpRequestException`) | Hai tiến trình độc lập; máy khách bắt ngoại lệ mạng. |
