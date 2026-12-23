# BookGraphql — Thực hành GraphQL cơ bản (Bài 4 - Phần 2)

Dự án minh họa cơ chế cốt lõi của một máy chủ GraphQL tối giản bằng ASP.NET Core Minimal API và máy khách Console dùng `HttpClient` + `JsonElement` (không dùng thư viện GraphQL bên ngoài).

---

## 1. Cấu trúc thư mục

```text
BookGraphql/
├─ BookGraphql.slnx
├─ .gitignore
├─ requests.http
├─ README.md
└─ src/
   ├─ BookGraphql.Api/
   │  ├─ Properties/launchSettings.json   (cổng mặc định http://localhost:5200)
   │  ├─ BookGraphql.Api.csproj
   │  └─ Program.cs                       (Lược đồ Book, MapPost("/graphql"), ParseBookFields, ExecuteQuery, ShapeBook)
   └─ BookGraphql.Client/
      ├─ BookGraphql.Client.csproj
      └─ Program.cs                       (Gửi 3 truy vấn bằng HttpClient + JsonElement)
```

---

## 2. Hướng dẫn biên dịch và chạy

### Biên dịch Solution
```powershell
dotnet build BookGraphql.slnx
```

### Terminal 1 — Chạy máy chủ (cổng 5200)
```powershell
dotnet run --project src/BookGraphql.Api --urls http://localhost:5200
```

### Terminal 2 — Chạy máy khách
```powershell
dotnet run --project src/BookGraphql.Client -- http://localhost:5200
```

---

## 3. Kết quả chạy thực tế

Khi chạy `BookGraphql.Client` kết nối tới `http://localhost:5200`, cùng một điểm cuối `POST /graphql` trả về 3 kết quả khác nhau tùy theo truy vấn máy khách gửi lên:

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
      "title": "Distributed Systems"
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
      "title": "Distributed Systems",
      "author": "Maarten van Steen",
      "year": 2023,
      "genre": "Systems"
    }
  ]
}

Truy van loi - yeu cau truong khong ho tro
------------------------------------------
Loi 400: Truong khong ho tro: price. Cac truong ho tro: id, title, author, year, genre
```

---

## 4. Bảng phá thử (Phán đoán & Kết quả thật)

| Thao tác | Dự đoán | Kết quả thật (đã chạy) | Giải thích |
| :--- | :--- | :--- | :--- |
| Truy vấn `{ books { Title } }` | Lỗi 400 vì sai chữ hoa/thường tên trường | `400`: `"Truong khong ho tro: Title. Cac truong ho tro: id, title, author, year, genre"` | Danh sách `supportedFields` kiểm tra bằng `StringComparer.Ordinal` (phân biệt hoa/thường). |
| Truy vấn `{ book(id: 3) { title } }` | Lỗi 400 vì bản tối giản chưa có `book` và argument | `400`: `"Truy van can co dang: query { books { id title } }."` | `ParseBookFields` dùng Regex tìm đúng mẫu `books { ... }`, không khớp được `book(id: 3)`. |
| Thân `{ "query": "" }` | Lỗi 400 báo truy vấn rỗng | `400`: `"Truy van GraphQL khong duoc rong."` | Bị chặn ngay ở nấc 1 (`string.IsNullOrWhiteSpace(query)`) trong `ExecuteQuery`. |
| Gửi `GET /graphql` | Lỗi 405 Method Not Allowed | `405 Method Not Allowed` (body rỗng) | Máy chủ chỉ ánh xạ `app.MapPost("/graphql", ...)`, không đăng ký `MapGet("/graphql")`. |
| Đổi `Content-Type` sang `text/plain` | Lỗi 415 Unsupported Media Type | `415 Unsupported Media Type` (body rỗng) | Minimal API model binding với `GraphqlRequest` yêu cầu header `Content-Type: application/json`. |
| Tắt máy chủ rồi chạy `BookGraphql.Client` | Máy khách bắt ngoại lệ mạng, không sập | In thông báo lỗi kết nối (`No connection could be made because the target machine actively refused it`) và thoát êm | Khối `try ... catch (HttpRequestException)` xử lý lỗi kết nối ở tầng HTTP, tách biệt 2 tiến trình. |
