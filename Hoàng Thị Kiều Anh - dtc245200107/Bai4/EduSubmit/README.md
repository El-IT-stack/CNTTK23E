# Bài 4 — EduSubmit GraphQL

Thực hành Phần 3, trang 50–64 của tài liệu *Bài 4 — Các kiểu API phía máy khách: REST và GraphQL*. Solution dùng .NET 10, gồm ASP.NET Core Minimal API và console client. API và client dùng `http://localhost:5000`.

## Chạy trên PowerShell

Mở hai terminal từ thư mục `bai4/EduSubmit`. Nếu EduSubmit của Bài 2 hoặc Bài 3 còn dùng cổng 5000, dừng tiến trình đó bằng `Ctrl+C` trong terminal tương ứng.

Terminal 1 dựng solution và chạy API.

```powershell
dotnet build EduSubmit.slnx
dotnet run --project src/Submission.GraphqlApi --urls http://localhost:5000
```

Terminal 2 kiểm tra API rồi chạy client.

```powershell
curl.exe -i http://localhost:5000/
dotnet run --project src/Submission.GraphqlClient -- http://localhost:5000
```

Mở [requests.http](requests.http) bằng REST Client trong VS Code và chọn **Send Request** cho từng ca.

## Tám bước thực hành

| Bước | Kết quả |
| --- | --- |
| 1 | Solution `EduSubmit.slnx` gồm `Submission.GraphqlApi` và `Submission.GraphqlClient`. |
| 2 | `Program.cs` định nghĩa `Assignment`, `Submission` và tạo 3 bài tập mẫu trong bộ nhớ. |
| 3 | `GET /` trả thông tin dịch vụ. `POST /graphql` dùng lại một `SimpleGraphqlExecutor` cho các yêu cầu. |
| 4 | `Execute` kiểm tra truy vấn rỗng, dạng tập chọn và tên trường được hỗ trợ. |
| 5 | `ShapeAssignment` chọn khóa bằng `switch`, định dạng ngày và tính `submissionCount`. BT1 bổ sung `maxPoints`. |
| 6 | Client gửi truy vấn danh sách sinh viên, bảng điều khiển giảng viên và truy vấn lỗi `score`. |
| 7 | Client đo số byte thân phản hồi từ REST và truy vấn GraphQL rút gọn. |
| 8 | `requests.http` lưu 15 ca HTTP, trong đó có đủ 8 ca phá thử ở trang 60. |

## Thiết kế

1. **Màn hình cần trường nào?** Danh sách sinh viên dùng `id`, `title`, `isOpen`. Bảng điều khiển giảng viên dùng `id`, `title`, `dueDate`, `submissionCount`.
2. **Kiểu và quan hệ là gì?** Một `Assignment` có danh sách `Submission`. REST trả danh sách lượt nộp cùng dữ liệu bài tập. GraphQL dùng tập chọn phẳng và cho phép lấy số lượt nộp đã tính.
3. **Điểm vào ở đâu?** `POST /graphql` nhận JSON có khóa `query`. Trường gốc `Query.assignments` đọc danh sách bài tập, không nhận tham số. `GET /api/assignments` phục vụ so sánh kích thước.
4. **Resolver lấy dữ liệu từ đâu?** Dữ liệu nằm trong bộ nhớ. Resolver đọc thuộc tính, định dạng `dueDate` thành `yyyy-MM-dd` và tính `submissionCount` bằng `Submissions.Count`. `Dictionary<string, object?>` chỉ đưa các khóa được hỏi vào JSON. Client dùng `JsonElement` để đọc cả hai hình dạng dữ liệu bằng cùng một kiểu phản hồi.
5. **Lỗi và giới hạn là gì?** Truy vấn rỗng, sai dạng hoặc chứa trường lạ trả HTTP 400 với `data: null` và mảng `errors`. Truy vấn hợp lệ trả HTTP 200 với `data`. Bộ phân tích Regex minh họa tập chọn phẳng, có giới hạn với argument, truy vấn lồng và nhiều trường gốc.

```graphql
type Assignment {
  id: ID!
  title: String!
  description: String!
  dueDate: String!
  isOpen: Boolean!
  submissionCount: Int!
  maxPoints: Int!
}

type Query {
  assignments: [Assignment!]!
}
```

Trong EduSubmit, REST phù hợp với thao tác nộp bài và tra cứu tài nguyên qua URL ổn định. GraphQL phù hợp với các màn hình tổng hợp khi sinh viên và giảng viên cần những tập trường khác nhau.

## Kết quả chạy

Build thành công với 0 lỗi, 0 cảnh báo. Cả 15 ca HTTP trả đúng trạng thái dự kiến.

| Ca client | Kết quả thực tế |
| --- | --- |
| Danh sách sinh viên | HTTP 200, mỗi bài chỉ có `id`, `title`, `isOpen`. |
| Bảng điều khiển giảng viên | HTTP 200, mỗi bài có `id`, `title`, `dueDate`, `submissionCount`. Số lượt nộp lần lượt là 2, 1, 0. |
| Truy vấn `score` | In `Loi 400: Truong khong ho tro: score.` rồi tiếp tục đo byte. |
| API đã dừng | Client báo lỗi kết nối và trả mã thoát 1. |

| Yêu cầu | Kích thước thân phản hồi |
| --- | ---: |
| REST `GET /api/assignments` | 636 byte |
| GraphQL `POST /graphql` với `id title isOpen` | 189 byte |

GraphQL giảm khoảng 70% số byte cho màn hình danh sách. Client đếm byte từ thân HTTP thực tế, trước khi định dạng JSON để in. Mốc 596 và 207 byte trong tài liệu là số đo của mẫu trên slide. Bản này dùng nội dung mẫu cho hai bài được rút gọn bằng dấu ba chấm trong PDF và đưa `maxPoints` của BT1 vào dữ liệu REST.

Từ số đo thực tế, mức giảm chính xác đến hai chữ số thập phân là `(636 - 189) / 636 × 100 ≈ 70,28%`.

  ### Ảnh minh chứng terminal

**Danh sách sinh viên.** Mỗi bài tập có `id`, `title` và `isOpen`.

![Truy vấn rút gọn trả về danh sách bài tập](anhminhchung/01-compact-query.png)

**Bảng điều khiển giảng viên.** API trả ngày đến hạn và số lượt nộp lần lượt là 2, 1, 0.

![Bảng điều khiển hiển thị dueDate và submissionCount](anhminhchung/02-teacher-dashboard.png)

**Truy vấn lỗi và so sánh kích thước.** Hỏi trường `score` trả HTTP 400. Client đo được 636 byte cho REST và 189 byte cho GraphQL.

![Terminal hiển thị HTTP 400 và số byte thực đo](anhminhchung/03-error-and-comparison.png)

**BT1.** Truy vấn `maxPoints` trả HTTP 200 và điểm tối đa 10 cho cả ba bài tập.

![Truy vấn maxPoints trả về điểm tối đa của ba bài tập](anhminhchung/04-max-points.png)

## Phá thử

| Thao tác | Dự đoán | Kết quả thực tế | Giải thích |
| --- | --- | --- | --- |
| Hỏi `{ assignments { Title } }` | HTTP 400 | 400, `Truong khong ho tro: Title.` | Tên trường được đối chiếu theo `Ordinal`. |
| Hỏi `{ assignments { title submissions { status } } }` | HTTP 400 | 400, `Truy van can co dang…` | Regex của tập chọn phẳng không nhận dấu ngoặc lồng. |
| Hỏi `{ assignment(id: 1) { title } }` | HTTP 400 | 400, `Truy van can co dang…` | Mẫu tìm `assignments` kèm tập chọn trường. |
| Hỏi `{ assignments { id id title } }` | HTTP 200, một khóa `id` | 200, mỗi bài có `id` và `title` | `Distinct` loại tên trường lặp. |
| Hỏi `query { banana { id } assignments { id } }` | HTTP 200, chỉ có `assignments` | 200, mỗi bài có một khóa `id` | Regex tìm cụm `assignments` bên trong văn bản nên bỏ qua `banana`. |
| Gửi POST thiếu `Content-Type` | HTTP 415 | 415 Unsupported Media Type | ASP.NET Core cần kiểu nội dung JSON để đọc thân yêu cầu. |
| Gửi `GET /graphql?query=…` | HTTP 405 | 405 Method Not Allowed | Tuyến GraphQL chỉ ánh xạ POST. |
| Gửi thân với khóa `q` | HTTP 400 | 400, `Truy van GraphQL khong duoc rong.` | Khóa sai khiến thuộc tính `Query` nhận giá trị null. |

