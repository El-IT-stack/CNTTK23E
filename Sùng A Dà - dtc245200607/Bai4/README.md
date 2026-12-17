# Bài 4 — REST và GraphQL

Mã nguồn thực hành phần BookGraphql và phần áp dụng vào EduSubmit GraphQL. Dữ liệu mẫu lưu trong bộ nhớ; khởi động lại API sẽ tạo lại dữ liệu ban đầu.

## Cấu trúc

| Project | Vai trò | Cổng mặc định |
| --- | --- | --- |
| `BookGraphql.Api` | API GraphQL tối giản cho sách | 5200 |
| `BookGraphql.Client` | Máy khách thử ba truy vấn sách | — |
| `Submission.GraphqlApi` | API bài tập, resolver, truy vấn lồng, mutation và REST để đối chiếu | 5000 |
| `Submission.GraphqlClient` | Hai màn hình, alias, variable, lỗi và đo 10 lượt gọi | — |

BookGraphql theo lược đồ `Book` có `id`, `title`, `author`, `year`, `genre`; API có năm sách mẫu và hỗ trợ lọc `books(genre:)`, lấy `book(id:)` và mutation `addBook(...)`. Máy khách sách in ba ca chính: truy vấn gọn, truy vấn đủ trường và trường sai.

## Chạy

Mở hai terminal tại thư mục này:

```powershell
dotnet run --project src/BookGraphql.Api --urls http://localhost:5200
dotnet run --project src/BookGraphql.Client
```

Mở thêm hai terminal để chạy phần EduSubmit:

```powershell
dotnet run --project src/Submission.GraphqlApi --urls http://localhost:5000
dotnet run --project src/Submission.GraphqlClient
```

Máy khách nhận URL GraphQL tùy chọn ở tham số thứ nhất; máy khách EduSubmit nhận URL REST tùy chọn ở tham số thứ hai.

## Thiết kế

1. **Màn hình và trường:** danh sách sinh viên cần `id`, `title`, `isOpen`; bảng điều khiển giảng viên cần `id`, `title`, `dueDate`, `submissionCount`, `maxPoints`. Trang sách chọn những trường sách nó cần.
2. **Kiểu và quan hệ:** `Book`, `Assignment`, `Submission`, `Student`; một `Assignment` có nhiều `Submission`.
3. **Điểm vào:** `POST /graphql`, các trường đọc ở `Query`, thao tác ghi ở `Mutation`. `assignment(id:)` và `book(id:)` nhận argument; truy vấn cũng đọc `variables` để tránh nối chuỗi đầu vào.
4. **Resolver:** dữ liệu lấy từ danh sách trong bộ nhớ. `dueDate` được định dạng `yyyy-MM-dd`; `submissionCount` đếm lượt nộp; `gradedRate` tính tỉ lệ đã chấm.
5. **Lỗi:** truy vấn rỗng, sai cú pháp và trường không hỗ trợ trả HTTP 400 cùng `data: null` và `errors`. Máy khách kiểm tra status trước khi đọc data. Dữ liệu không tìm thấy trả `null`; mutation nộp vào bài đã đóng trả lỗi.

### REST hay GraphQL

REST phù hợp với thao tác tài nguyên ổn định và tài nguyên công khai; GraphQL phù hợp với màn hình tổng hợp cần các hình dạng trường khác nhau. REST `GET /api/assignments` trả DTO đầy đủ. GraphQL dùng cùng `POST /graphql`, nhưng client tự chọn trường. Với tập dữ liệu nhỏ, thời gian có thể gần nhau vì GraphQL cần phân tích truy vấn; số byte là phép đo phù hợp hơn cho mục tiêu giảm dữ liệu truyền. GraphQL cũng cần giới hạn độ sâu/chi phí truy vấn trong hệ thống thật để tránh truy vấn quá nặng.

## GraphQL SDL tham khảo cho bảng điều khiển (BT4)

```graphql
type Query {
  assignments: [Assignment!]!
}

type Assignment {
  id: ID!
  title: String!
  submissionCount: Int!
  gradedRate: Float!
  lateStudents: [Student!]!
}

type Student {
  studentCode: String!
}
```

## Truy vấn lồng và phép đo

`Submission.GraphqlApi` có parser đệ quy cho selection set, alias, argument, variable và mutation. Ví dụ truy vấn lồng:

```graphql
query {
  assignments {
    id
    title
    submissions { studentCode status }
  }
}
```

Client gọi REST và GraphQL 10 lần, cộng số byte body và thời gian tổng. Kết quả phụ thuộc môi trường và dữ liệu mẫu nên được in ra lúc chạy, không ghi cứng trong README.

## Ca phá thử

| Thao tác | Dự đoán | Kết quả mong đợi | Giải thích |
| --- | --- | --- | --- |
| `books { Title }` | 400 | `Truong khong ho tro: Title.` | Tên trường phân biệt hoa thường. |
| `book(id: 3) { title }` | 200 | Trả sách có id 3 | Argument `id` chọn một cuốn sách. |
| Gửi query rỗng | 400 | `errors` có thông báo truy vấn rỗng | Kiểm tra trước khi thực thi resolver. |
| `assignments { id score }` | 400 | `errors` nêu `score` không có trong `Assignment` | Kiểm tra theo danh sách trường của kiểu. |
| `assignments { submissions { studentCode status } }` | 200 | JSON lồng đúng selection | Parser gọi đệ quy cho selection set con. |
| Gửi variable `$id = 2` cho `assignment(id:)` | 200 | Chỉ trả các trường được hỏi của bài 2 | Giá trị variable truyền riêng trong JSON. |
| GET `/graphql` | 405 | Method Not Allowed | Điểm cuối chỉ ánh xạ POST. |
| Dừng API rồi chạy client | Không có HTTP status | Máy khách in lỗi kết nối và tiếp tục | API và client là hai tiến trình. |

## Giao thức HTTP

Các request mẫu cho GET dịch vụ/schema, REST, truy vấn hợp lệ, alias, nested query, argument/variable, mutation và ca lỗi nằm trong [`requests.http`](requests.http).
