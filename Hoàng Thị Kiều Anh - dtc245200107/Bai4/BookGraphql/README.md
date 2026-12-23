# Bài 4 — BookGraphql

Thực hành Phần 2, trang 30–49 của tài liệu *Bài 4 — Các kiểu API phía máy khách: REST và GraphQL*. Solution gồm ASP.NET Core Minimal API và console client trên .NET 10. Hai tiến trình giao tiếp qua HTTP, dùng thư viện có sẵn của .NET.

## Chạy bài thực hành

Từ thư mục `bai4/BookGraphql`, mở hai terminal PowerShell.

Terminal 1 dựng solution và chạy máy chủ cổng 5200.

```powershell
dotnet build BookGraphql.slnx
dotnet run --project src/BookGraphql.Api --urls http://localhost:5200
```

Terminal 2 chạy máy khách.

```powershell
dotnet run --project src/BookGraphql.Client -- http://localhost:5200
```

Mở [requests.http](requests.http) bằng REST Client trong VS Code, sau đó dùng **Send Request** cho từng ca.

## Tám bước thực hành

| Bước | Nội dung |
| --- | --- |
| 1 | Dựng solution gồm `BookGraphql.Api` và `BookGraphql.Client`. |
| 2 | Đối chiếu SDL với record `Book` và tạo 5 sách mẫu trong bộ nhớ. |
| 3 | Dùng `GET /` để trả thông tin dịch vụ và `POST /graphql` để nhận truy vấn. |
| 4 | Dùng `ParseBookFields` chuẩn hóa khoảng trắng, đọc tên trường bằng Regex và loại trường trùng. |
| 5 | Dùng `ExecuteQuery` kiểm tra truy vấn rỗng, cấu trúc chọn trường và tên trường được hỗ trợ. |
| 6 | Dùng `ShapeBook` định hình từng cuốn bằng `switch` theo danh sách trường đã chọn. |
| 7 | Trả `data` khi thành công và `errors` khi có lỗi. Console client trình diễn hai truy vấn hợp lệ và một truy vấn lỗi. |
| 8 | Chạy `requests.http`, đối chiếu dự đoán với phản hồi và ghi bảng phá thử. |

## Năm câu hỏi thiết kế

1. **Màn hình cần trường nào?** Danh sách rút gọn dùng `id`, `title`. Danh sách đầy đủ dùng thêm `author`, `year`, `genre`.
2. **Kiểu và quan hệ là gì?** `Query.books` trả danh sách sách có thể rỗng. Danh sách và từng phần tử đều không null. `id`, `title`, `author` là trường bắt buộc theo SDL.
3. **Điểm vào ở đâu?** Máy khách gửi JSON chứa khóa `query` qua `POST /graphql`. Trường gốc `books` đọc dữ liệu và nhận tập trường đơn giản.
4. **Resolver lấy dữ liệu từ đâu?** `ShapeBook` đọc dữ liệu từ record `Book` trong bộ nhớ. `Dictionary<string, object?>` chỉ tạo khóa cho trường được chọn và giữ được giá trị số hoặc chuỗi. Client dùng `JsonElement` để đọc hai hình dạng JSON bằng cùng một kiểu phản hồi.
5. **Lỗi và giới hạn là gì?** Truy vấn rỗng, mẫu truy vấn sai hoặc tên trường lạ trả 400 với mảng `errors`. Sai phương thức trả 405 và thiếu `Content-Type` trả 415. Regex minh họa tập chọn phẳng, có giới hạn với argument, alias, truy vấn lồng và các cú pháp GraphQL khác.

### SDL minh họa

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

Bản thực hành ánh xạ `id` vào `int Id` nên gửi số nguyên trong JSON, theo ví dụ của tài liệu. Tên trường được so sánh theo `Ordinal`. Logic ánh xạ HTTP dùng `HasErrors`, còn JSON chỉ gồm `data` và `errors`.

### Luyện tập trang 47

Ba truy vấn sau dùng lược đồ **BookGraphql mở rộng** trong đề luyện tập. Có thể đọc và đối chiếu cú pháp theo SDL ở trang 47.

```graphql
query KeSachWeb {
  books(genre: "Web") {
    title
  }
}

query ChiTiet($id: ID!) {
  book(id: $id) {
    title
    author
    year
  }
}

mutation ThemSach {
  addBook(title: "Clean Architecture", author: "Robert C. Martin") {
    id
    title
  }
}
```

Với `ChiTiet`, gửi giá trị biến riêng trong JSON, ví dụ `"variables": {"id": "3"}`.

## Kết quả chạy

Build thành công với 0 cảnh báo và 0 lỗi. Cả 11 ca trong `requests.http` trả đúng mã dự kiến. Hai truy vấn hợp lệ trả đủ 5 sách và chỉ có các trường được chọn. Đây là trích đoạn từ kết quả chạy console client, giữ phần tử đầu tiên của mỗi danh sách để dễ đối chiếu.

```text
Truy van rut gon - chi can id va title
  {"id":1,"title":"C# in Depth"}

Truy van day du - tat ca cac truong
  {"id":1,"title":"C# in Depth","author":"Jon Skeet","year":2019,"genre":"Programming"}

Truy van loi - yeu cau truong khong ho tro
  Loi 400: Truong khong ho tro: price. Cac truong ho tro: id, title, author, year, genre
```

  ### Ảnh minh chứng terminal

**Truy vấn rút gọn.** Cả 5 cuốn sách chỉ có `id` và `title`.

![Truy vấn rút gọn trả về 5 cuốn sách](anhminhchung/01-compact-query.png)

**Truy vấn đầy đủ.** Mỗi cuốn có `id`, `title`, `author`, `year` và `genre`.

![Truy vấn đầy đủ trả về 5 trường cho mỗi cuốn sách](anhminhchung/02-full-query.png)

**Truy vấn lỗi.** API trả HTTP 400 khi client hỏi trường `price`.

![Terminal hiển thị HTTP 400 cho trường price](anhminhchung/03-invalid-query.png)

GraphQL phù hợp với hai danh sách sách vì mỗi màn hình tự chọn các trường cần hiển thị qua cùng một điểm cuối. REST phù hợp khi máy khách cần một biểu diễn cố định của tài nguyên qua URL riêng.

## Phá thử

| Thao tác | Dự đoán | Kết quả thực tế | Giải thích |
| --- | --- | --- | --- |
| Hỏi `price` | HTTP 400 | 400, `Truong khong ho tro: price.` | `price` nằm ngoài tập trường hỗ trợ. |
| Gửi `{"query":""}` | HTTP 400 | 400, `Truy van GraphQL khong duoc rong.` | `ExecuteQuery` phát hiện chuỗi rỗng trước khi chạy Regex. |
| Hỏi `Title` | HTTP 400 | 400, `Truong khong ho tro: Title.` | `Ordinal` phân biệt `Title` và `title`. |
| Hỏi `book(id: 3) { title }` | HTTP 400 | 400, `Truy van can co dang: query { books { id title } }.` | Regex tìm tập trường sau `books`. |
| Gửi `GET /graphql` | HTTP 405 | 405 Method Not Allowed | Tuyến `/graphql` chỉ ánh xạ POST. |
| Bỏ `Content-Type` | HTTP 415 | 415 Unsupported Media Type | Bộ đọc JSON của ASP.NET Core cần kiểu nội dung tương ứng. |
| Hỏi `id id title` | HTTP 200, một khóa `id` | 200, mỗi sách có `id` và `title` | `Distinct` loại tên trường lặp. |
| Dừng API rồi chạy client | Báo lỗi kết nối | In `Loi ket noi`, mã thoát 1 | Client bắt `HttpRequestException` và báo địa chỉ máy chủ. |

