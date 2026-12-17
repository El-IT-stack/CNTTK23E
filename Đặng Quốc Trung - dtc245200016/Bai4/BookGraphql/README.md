# BookGraphql

Phần BookGraphql của Bài 4 minh họa cách một máy khách chọn đúng trường cần
dùng qua một endpoint `POST /graphql`. Đây là bộ thực thi học tập bằng Regex,
không phải GraphQL engine đầy đủ.

## Lược đồ và dữ liệu

`Book` trong SDL ánh xạ với record `Book` của C#: tên trường GraphQL dùng
camelCase (`id`, `title`) còn thuộc tính C# dùng PascalCase (`Id`, `Title`).
`ID!` và `String!` là giá trị không null; `Int` có thể null theo SDL;
`[Book!]!` là danh sách không null và mỗi phần tử `Book` cũng không null.
Hợp đồng đầy đủ nằm trong `schema.graphql`; dữ liệu gồm năm sách trong bộ nhớ,
trong đó có hai sách thể loại `Web`.

## Build và chạy

Từ thư mục `Bai4`:

```powershell
dotnet build "BookGraphql/BookGraphql.slnx" --tl:off
dotnet run --project BookGraphql/src/BookGraphql.Api --urls http://localhost:5200
```

Mở terminal thứ hai:

```powershell
dotnet run --project BookGraphql/src/BookGraphql.Client -- http://localhost:5200
```

Có thể mở `requests.http` bằng REST Client trong VS Code và bấm **Send
Request** cho từng khối. Lần xác minh ngày 02/12/2026: solution build thành
công, 0 warning và 0 error.

## Kết quả máy khách thực tế

- Truy vấn gọn: HTTP 200, năm phần tử chỉ có `id`, `title`.
- Truy vấn đủ: HTTP 200, năm phần tử có đủ năm trường.
- Truy vấn chứa `price`: HTTP 400, `Truong khong ho tro: price`; client tiếp
  tục có kiểm soát và không crash.
- Khi API tắt: client in `Khong the ket noi may chu ... actively refused it`
  và kết thúc với exit code 1.

Máy khách đọc `errors` trước `data`. `JsonElement` được dùng vì hình dạng của
`data` đổi theo selection set; không thể dùng một DTO cố định cho mọi query.
Resolver dùng `Dictionary<string, object?>` để chỉ thêm đúng các khóa được yêu
cầu, tránh trả thừa `author`, `year`, `genre` ở truy vấn gọn.

## Bảng phá thử

Các cột dự đoán được viết theo đặc tả trước khi chạy. Cột thực tế được cập
nhật sau khi chạy API thật tại cổng 5200.

| Thao tác | Dự đoán trước khi chạy | Kết quả chạy thực tế | Giải thích |
|---|---|---|---|
| `GET /` | 200 | 200, JSON tên dịch vụ và endpoint | Route gốc hợp lệ. |
| Query `id title` | 200, chỉ hai trường | 200, 5 sách chỉ có `id`, `title` | `ShapeBook` dựng dữ liệu theo selection set. |
| Query đủ 5 trường | 200 | 200, 5 sách đủ trường | Tất cả tên trường thuộc danh sách hỗ trợ. |
| Query có `price` | 400 | 400, `Truong khong ho tro: price` | Kiểm tra tên trường trước resolver. |
| Query rỗng | 400 | 400, `Truy van khong duoc de trong.` | Kiểm tra null/rỗng trước Regex. |
| Trường `Title` | 400 | 400, `Truong khong ho tro: Title` | Tên trường phân biệt hoa thường. |
| `GET /graphql` | 405 | 405 | Endpoint chỉ ánh xạ POST. |
| POST thiếu Content-Type | 415 | 415 | Minimal API từ chối bind JSON khi media type sai. |
| `book(id: 3)` | 400 | 400, sai dạng `books { ... }` | Bản tối giản chưa hỗ trợ argument/root `book`. |
| `id id title` | 200, một khóa `id` | 200, mỗi object có một `id` | `Distinct` loại field trùng trước resolver. |
| Chạy client khi API tắt | Báo lỗi, không crash | Báo connection refused, exit code 1 | `HttpRequestException` được bắt ở client. |

## PI 4.2 – ba truy vấn cho lược đồ mở rộng

Các đáp án sau dành cho lược đồ BookGraphql mở rộng để chép tay. API Regex
hiện tại chưa cài filter, variable, root `book` hay mutation, vì vậy không
khẳng định ba truy vấn này chạy trên API tối giản.

### A. Tên sách thuộc thể loại Web

```graphql
query {
  books(genre: "Web") {
    title
  }
}
```

### B. Chi tiết sách theo id dùng variable

```graphql
query ChiTiet($id: ID!) {
  book(id: $id) {
    title
    author
    year
  }
}
```

Variables:

```json
{
  "id": "3"
}
```

### C. Thêm sách Clean Architecture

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

## Giới hạn và xử lý lỗi

`ParseBookFields` chuẩn hóa khoảng trắng, tìm `books { ... }`, loại trường
trùng và giữ phân biệt hoa thường. `ExecuteQuery` lần lượt kiểm tra query rỗng,
sai dạng, trường lạ rồi mới thực thi. Regex không hiểu AST, fragment, directive,
alias, variable, nested selection hay mutation; hệ thống thật nên dùng Hot
Chocolate hoặc GraphQL.NET để có parser, validation và execution đúng chuẩn.

## Minh chứng kiểm thử thực tế

Ảnh chụp gồm build, máy chủ, ba truy vấn client, ba request riêng và bảy
tình huống phá thử. [Xem 7 ảnh BookGraphql](../README.md#bookgraphql).
