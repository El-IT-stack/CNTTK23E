# Bài 4 – Phần 2: Thực hành GraphQL cơ bản với BookGraphql

- **Sinh viên thực hiện:** Trịnh Ngọc Tường
- **Mã sinh viên:** `dtc245200211`
- **Lớp:** K23.K1.D2.2627.CNTT K23E
- **Học phần:** Phát triển ứng dụng phân tán
- **Giảng viên hướng dẫn:** TS. Dương Thu Mây

---

## 1. Cấu trúc thư mục `Bai4/BookGraphql`

```text
Bai4/BookGraphql/
├── BookGraphql.slnx
├── .gitignore
├── README.md
├── requests.http                     # 9 ca kiểm thử REST Client (tối thiểu >= 6 ca)
└── src/
    ├── BookGraphql.Api/
    │   ├── BookGraphql.Api.csproj
    │   ├── Program.cs                # Lược đồ record Book, MapPost("/graphql"), 4 nấc ExecuteQuery, ShapeBook, GraphqlResponse
    │   └── Properties/
    │       └── launchSettings.json   # Cấu hình cổng http://localhost:5200
    └── BookGraphql.Client/
        ├── BookGraphql.Client.csproj
        └── Program.cs                # HttpClient gửi 3 truy vấn (compact, full, invalid) + đọc JsonElement
```

---

## 2. Đối chiếu Lược đồ SDL và Cài đặt C# (Bước 2)

| Lược đồ GraphQL (SDL) | Kiểu dữ liệu C# (`Program.cs`) | Ghi chú ánh xạ |
|---|---|---|
| `type Book` | `record Book(...)` | Kiểu đối tượng sách |
| `id: ID!` | `int Id` | Khóa định danh không rỗng |
| `title: String!` | `string Title` | Tên sách (`camelCase` ↔ `PascalCase`) |
| `author: String!` | `string Author` | Tác giả |
| `year: Int` | `int Year` | Năm xuất bản |
| `genre: String` | `string Genre` | Thể loại |
| `type Query { books: [Book!]! }` | `List<Book> books` | 5 cuốn sách mẫu trong RAM |

---

## 3. Kết quả chạy

Ảnh chụp màn hình chạy thật hai tiến trình `BookGraphql.Api` (cổng `5200`) và `BookGraphql.Client` hiển thị đủ 3 khối kết quả (Slide 40):

![Kết quả chạy BookGraphql 1](../anh/ket-qua-chay1.png)
![Kết quả chạy BookGraphql 2](../anh/ket-qua-chay2.png)
![Kết quả chạy BookGraphql 3](../anh/ket-qua-chay3.png)
![Kết quả chạy BookGraphql 4](../anh/ket-qua-chay4.png)

**Tóm tắt 3 khối kết quả khi chạy `BookGraphql.Client`:**
1. **Truy vấn rút gọn (`id`, `title`):** Trả về `200 OK` với JSON `data.books`, mỗi cuốn chỉ có đúng **2 khóa** (`id`, `title`).
2. **Truy vấn đầy đủ (`id`, `title`, `author`, `year`, `genre`):** Trả về `200 OK` với JSON `data.books`, mỗi cuốn có đủ **5 khóa**.
3. **Truy vấn lỗi (`id`, `price`):** Máy chủ chặn ngay ở bước kiểm tra lược đồ (nấc 3), trả về `400 Bad Request` kèm `"errors": ["Truong khong ho tro: price. Cac truong ho tro: id, title, author, year, genre"]`. Máy khách kiểm tra `IsSuccessStatusCode` và `Errors` trước khi đọc `Data` nên không bị sập.

---

## 4. Bảng Phá thử BookGraphql (Bước 8 – Slide 41)

| STT | Thao tác | Dự đoán của em | Kết quả thật (đã chạy) | Giải thích |
|:---:|---|---|---|---|
| **1** | Truy vấn `{ books { Title } }` | Lỗi `400 Bad Request` vì chữ `T` viết hoa không khớp `title` | `400`: `"Truong khong ho tro: Title. Cac truong ho tro: id, title, author, year, genre"` | Tên trường GraphQL phân biệt chữ hoa/thường (`StringComparer.Ordinal`). |
| **2** | Truy vấn `{ book(id: 3) { title } }` | Lỗi `400 Bad Request` vì bản tối giản chỉ nhận `books { ... }` chưa hỗ trợ argument `book(id: ...)` | `400`: `"Truy van can co dang: query { books { id title } }."` | Regex trong `ParseBookFields` chỉ khớp mẫu `books { ... }`, bản học tập chưa có parser cho argument. |
| **3** | Thân JSON `{ "query": "" }` | Lỗi `400 Bad Request` báo truy vấn rỗng | `400`: `"Truy van GraphQL khong duoc rong."` | Bị chặn ngay ở nấc 1 trong `ExecuteQuery` (`string.IsNullOrWhiteSpace(query)`). |
| **4** | Gửi `GET /graphql` | Lỗi `405 Method Not Allowed` | `405 Method Not Allowed` | Máy chủ chỉ ánh xạ `app.MapPost("/graphql", ...)` nên phương thức `GET` bị từ chối. |
| **5** | Bỏ/sai header `Content-Type` (gửi `text/plain`) | Lỗi `415 Unsupported Media Type` | `415 Unsupported Media Type` | Model binding `(GraphqlRequest request)` của ASP.NET Core yêu cầu `Content-Type: application/json`. |
| **6** | Tắt máy chủ rồi chạy máy khách | Máy khách không sập mà báo lỗi kết nối bị từ chối | `HttpRequestException: No connection could be made because the target machine actively refused it. (localhost:5200)` | Hai tiến trình chạy độc lập; khối `try/catch (HttpRequestException)` ở máy khách bắt lỗi mạng an toàn. |

---

## 5. Luyện tập PI 4.2: Viết truy vấn cho 3 màn hình BookGraphql mở rộng (Slide 47–48)

### Ảnh chụp bài viết tay PI 4.2

![Bài viết tay PI 4.2](../anh/viettay.jpg)

### Câu A: Màn hình "Kệ sách Web" trên điện thoại (Argument viết thẳng)
*Yêu cầu: Chỉ lấy tên sách (`title`) thuộc thể loại `"Web"`.*

```graphql
query {
  books(genre: "Web") {
    title
  }
}
```

### Câu B: Màn hình chi tiết theo `id` do người dùng nhập (Dùng Variable)
*Yêu cầu: Lấy tên (`title`), tác giả (`author`), năm (`year`) của cuốn có `id` truyền qua biến.*

```graphql
query ChiTiet($id: ID!) {
  book(id: $id) {
    title
    author
    year
  }
}
```
Thân biến (`variables`) gửi kèm:
```json
{
  "variables": { "id": "3" }
}
```

### Câu C: Nút "Thêm sách" (Mutation)
*Yêu cầu: Thêm `"Clean Architecture"` của `"Robert C. Martin"`, nhận lại `id` và `title`.*

```graphql
mutation {
  addBook(
    title: "Clean Architecture",
    author: "Robert C. Martin") {
    id
    title
  }
}
```

---

## 6. Kiểm thử HTTP với `requests.http` (9 ca)

| Ca | Yêu cầu | Kết quả mong đợi | Kết quả thực tế |
|:---:|---|---|---|
| **1** | `GET /` | `200 OK` + `{ service, graphqlEndpoint }` | Đạt (`200 OK`) |
| **2** | `POST /graphql` (`{ books { id title } }`) | `200 OK` (mỗi sách 2 trường) | Đạt (`200 OK`) |
| **3** | `POST /graphql` (`{ books { id title author year genre } }`) | `200 OK` (mỗi sách 5 trường) | Đạt (`200 OK`) |
| **4** | `POST /graphql` (`{ books { id price } }`) | `400 Bad Request` (`Truong khong ho tro: price`) | Đạt (`400 Bad Request`) |
| **5** | `POST /graphql` (`{ "query": "" }`) | `400 Bad Request` (`Truy van GraphQL khong duoc rong.`) | Đạt (`400 Bad Request`) |
| **6** | `POST /graphql` (`{ books { Title } }`) | `400 Bad Request` (`Truong khong ho tro: Title`) | Đạt (`400 Bad Request`) |
| **7** | `POST /graphql` (`{ book(id: 3) { title } }`) | `400 Bad Request` (`Truy van can co dang...`) | Đạt (`400 Bad Request`) |
| **8** | `GET /graphql` | `405 Method Not Allowed` | Đạt (`405 Method Not Allowed`) |
| **9** | `POST /graphql` (không có `Content-Type: application/json`) | `415 Unsupported Media Type` | Đạt (`415 Unsupported Media Type`) |

---

## 7. Hướng dẫn chạy kiểm tra

```powershell
# Di chuyển vào thư mục BookGraphql
cd "Bai4/BookGraphql"

# Terminal 1: Khởi động máy chủ API ở cổng 5200
dotnet run --project src/BookGraphql.Api --urls http://localhost:5200

# Terminal 2: Chạy máy khách Console
dotnet run --project src/BookGraphql.Client -- http://localhost:5200
```
