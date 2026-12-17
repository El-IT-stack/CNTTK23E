# BookGraphql

## Chạy bài bằng .NET 10

Từ thư mục `BookGraphql`, chạy máy chủ ở cửa sổ thứ nhất và máy khách ở cửa sổ thứ hai.

```powershell
dotnet run --project src/BookGraphql.Api
```

```powershell
dotnet run --project src/BookGraphql.Client
```

Máy chủ nghe tại `http://localhost:5200`. Mở [requests.http](requests.http) để chạy riêng từng yêu cầu.

## Thiết kế

1. Màn hình danh sách cần id và title. Màn hình chi tiết thêm author, year và genre.
2. Book có mã và năm xuất bản kiểu số, tên sách, tác giả và thể loại kiểu chuỗi.
3. Máy khách gửi JSON chứa chuỗi query tới `POST /graphql`, chọn trường dưới gốc `books`.
4. Resolver tra thuộc tính của từng cuốn sách theo tên trường. Máy chủ dùng Dictionary để tạo đúng các khóa được hỏi. Máy khách dùng JsonElement để đọc hai hình dạng dữ liệu mà không cần một DTO cho từng màn hình.
5. Máy chủ kiểm tra truy vấn rỗng, cấu trúc và tên trường trước khi gọi resolver. Máy khách đọc mã HTTP và kiểm tra errors trước khi in data.

## Kết quả chạy

![Hai truy vấn thành công và một truy vấn lỗi của máy khách BookGraphql](anh/ket-qua-client.png)

Truy vấn gọn trả HTTP 200 với 5 sách, mỗi sách có id và title. Truy vấn đầy đủ trả HTTP 200 với 5 trường mỗi sách. Truy vấn price trả HTTP 400 và thông báo trường không hỗ trợ.

## Phá thử

| Thao tác | Dự đoán trước khi chạy | Kết quả thực tế | Giải thích |
|---|---|---|---|
| Chọn Title | 400 | 400, lỗi trường Title | Tên trường phân biệt hoa thường. |
| Truy vấn một bản ghi theo id | 400 | 400, lỗi dạng truy vấn | Bộ thực thi chỉ nhận danh sách trường phẳng dưới một trường gốc. |
| Bỏ Content-Type | 415 | 415, yêu cầu application/json | Máy chủ kiểm tra kiểu nội dung trước khi đọc JSON. |
| Gọi GET /graphql | 405 | 405, thân rỗng | Điểm cuối GraphQL chỉ nhận POST. |

## PI 4.2 — mẫu đối chiếu khi viết tay

Ba câu dưới đây dùng lược đồ mở rộng ở trang 47 của đề.

**A. Kệ sách Web** chỉ cần tên sách.

```graphql
query { books(genre: "Web") { title } }
```

**B. Chi tiết sách** nhận mã người dùng nhập qua biến. Ví dụ JSON variables là `{"id":"3"}`.

```graphql
query ChiTiet($id: ID!) { book(id: $id) { title author year } }
```

**C. Thêm sách** và lấy lại mã cùng tên vừa tạo.

```graphql
mutation {
  addBook(title: "Clean Architecture", author: "Robert C. Martin") { id title }
}
```
