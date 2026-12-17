# BookGraphql (.NET 10)

Bài thực hành tự cài đặt cơ chế GraphQL cơ bản bằng **ASP.NET Core Minimal API** và **Regex** trên .NET 10 (không dùng thư viện GraphQL bên ngoài).

## Cấu trúc thư mục

- `BookGraphql.slnx`: Solution chứa 2 project.
- `src/BookGraphql.Api/`: Minimal API chạy ở cổng `5200` (`http://localhost:5200`).
  - `Program.cs`: Chứa model `Book`, dữ liệu mẫu 5 cuốn sách, endpoint `GET /`, `POST /graphql`, bộ phân tích `ParseBookFields`, `ExecuteQuery` (4 nấc) và `ShapeBook`.
- `src/BookGraphql.Client/`: Console Client gửi tuần tự 3 truy vấn (`compactQuery`, `fullQuery`, `invalidQuery`) bằng `HttpClient`.
- `requests.http`: Tập 8 ca kiểm thử cho REST Client.

## Hướng dẫn chạy 2 tiến trình

Mở 2 cửa sổ terminal tại thư mục `BookGraphql/`:

```bash
# Terminal 1: Chạy BookGraphql.Api (cổng 5200)
dotnet run --project src/BookGraphql.Api

# Terminal 2: Chạy BookGraphql.Client
dotnet run --project src/BookGraphql.Client
```

![Kết quả chạy](images/ket-qua-chay.png)

---

## Bảng Phá thử (6 ca thí nghiệm)

| Thao tác | Dự đoán | Kết quả thật | Giải thích |
|---|---|---|---|
| 1. Sai hoa thường `Title`: `query { books { id Title } }` | Lỗi `400 Bad Request` vì tên trường phân biệt hoa thường | **HTTP 400 Bad Request**: `{"data":null,"errors":["Truong khong ho tro: Title."]}` | `ExecuteQuery` đối chiếu danh sách trường bằng `HashSet<string>(StringComparer.Ordinal)` nên `"Title"` không khớp `"title"` (nấc 3). |
| 2. Dùng argument `book(id: 3)`: `query { book(id: 3) { id title } }` | Lỗi `400 Bad Request` do chưa hỗ trợ argument và root `book` số ít | **HTTP 400 Bad Request**: `{"data":null,"errors":["Truy van can co dang: query { books { id title } }."]}` | `ParseBookFields` dùng Regex chỉ chấp nhận dạng `books { ... }` (không có ngoặc đơn tham số), nên bị chặn ở nấc 2. |
| 3. Query rỗng: `{"query": "   "}` | Lỗi `400 Bad Request` vì chuỗi truy vấn trống | **HTTP 400 Bad Request**: `{"data":null,"errors":["Truy van GraphQL khong duoc rong."]}` | `string.IsNullOrWhiteSpace(query)` bắt ở nấc 1 ngay trước khi chạy Regex phân tích. |
| 4. Gọi `GET /graphql` | Lỗi `405 Method Not Allowed` | **HTTP 405 Method Not Allowed** (body rỗng) | API chỉ ánh xạ `app.MapPost("/graphql", ...)` mà không đăng ký `GET` cho `/graphql`. |
| 5. Bỏ `Content-Type` khi `POST /graphql` | Lỗi `415 Unsupported Media Type` | **HTTP 415 Unsupported Media Type** (body rỗng) | Minimal API bind `GraphqlRequest` từ JSON body; thiếu `Content-Type: application/json` khiến middleware từ chối request trước khi vào endpoint. |
| 6. Tắt server rồi chạy `BookGraphql.Client` | Client gặp lỗi kết nối TCP tới cổng `5200` | `[Lỗi kết nối] Không thể kết nối tới http://localhost:5200/graphql: No connection could be made because the target machine actively refused it. (localhost:5200)` | Không có tiến trình nào lắng nghe tại `localhost:5200`, `HttpClient` ném `HttpRequestException` và được khối `try/catch` xử lý gọn, không sập chương trình. |

---

## Phần luyện tập PI 4.2 (Lược đồ mở rộng)

Cho lược đồ GraphQL mở rộng gồm: `books(genre: String)`, `book(id: ID!)`, và `addBook(title: String!, author: String!)`.

### Câu A: Lấy `title` của sách thể loại `"Web"` (dùng argument)
```graphql
query {
  books(genre: "Web") {
    title
  }
}
```

### Câu B: Lấy `title`, `author`, `year` theo `$id: ID!` (dùng variable)
**Query:**
```graphql
query GetBookById($id: ID!) {
  book(id: $id) {
    title
    author
    year
  }
}
```

**JSON Variables mẫu:**
```json
{
  "id": "3"
}
```

### Câu C: Mutation thêm `"Clean Architecture"` của `"Robert C. Martin"`, trả về `id` và `title`
```graphql
mutation {
  addBook(title: "Clean Architecture", author: "Robert C. Martin") {
    id
    title
  }
}
```

