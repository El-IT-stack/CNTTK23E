# EduSubmit GraphQL (`GraphqlSubmissionSystem` · Phần 3 · Bài 4)

Ứng dụng minh họa điểm cuối `POST /graphql` trên hệ thống EduSubmit cho phép máy khách tự chọn trường dữ liệu cần lấy cho từng màn hình (danh sách gọn cho sinh viên, bảng điều khiển giảng viên, có thêm trường `maxPoints` theo BT1), kèm điểm cuối REST `GET /api/assignments` để đo và so sánh kích thước phản hồi.

## Cách chạy

Terminal 1 (máy chủ, cổng 5000):

```powershell
dotnet run --project src/Submission.GraphqlApi --urls http://localhost:5000
```

Terminal 2 (máy khách console):

```powershell
dotnet run --project src/Submission.GraphqlClient -- http://localhost:5000
```

## Thiết kế (5 câu hỏi thiết kế GraphQL)

1. **Màn hình cần trường nào?**
   - Danh sách bài tập trên điện thoại (sinh viên): `id`, `title`, `isOpen`.
   - Bảng điều khiển giảng viên: `id`, `title`, `dueDate`, `submissionCount`.
   - Mở rộng BT1: `id`, `title`, `maxPoints`.
2. **Kiểu và quan hệ là gì?**
   - Kiểu `Assignment` gồm: `id`, `title`, `description`, `dueDate`, `isOpen`, `maxPoints`, `submissionCount`.
   - Một `Assignment` có nhiều `Submission` (`studentCode`, `status`).
3. **Điểm vào ở đâu?**
   - `Query.assignments` (không tham số trong bản tối giản), nhận qua một điểm cuối duy nhất `POST /graphql`.
4. **Resolver lấy dữ liệu từ đâu?**
   - Các trường `id`, `title`, `description`, `isOpen`, `maxPoints` đọc trực tiếp từ thuộc tính của `Assignment`.
   - `dueDate` định dạng `DateOnly` sang chuỗi `yyyy-MM-dd`.
   - `submissionCount` là trường tính ra bằng `assignment.Submissions.Count`.
5. **Lỗi và giới hạn?**
   - Kiểm tra 3 nấc: truy vấn rỗng → `400`, sai cú pháp `assignments { ... }` → `400`, có trường không nằm trong `SupportedAssignmentFields` → `400` kèm `errors`. Hợp lệ → `200` kèm `data`.

### Lược đồ SDL tham khảo cho Bảng điều khiển giảng viên (BT4)

```graphql
type Assignment {
  id: ID!
  title: String!
  dueDate: String!
  submissionCount: Int!
  gradedRate: Float!
  lateStudents: [Student!]!
}

type Student {
  code: String!
  fullName: String!
}

type Query {
  dashboard(courseId: ID!): [Assignment!]!
}
```

## Giải thích kỹ thuật

### Vì sao máy chủ dùng `Dictionary<string, object?>` và máy khách dùng `JsonElement`?

- **Ở máy chủ (`Dictionary<string, object?>`)**: Hình dạng JSON trả về thay đổi theo từng truy vấn của máy khách. Nếu dùng một `record` hay DTO cố định, các trường không được hỏi vẫn bị tuần tự hóa với giá trị `null` hoặc mặc định. Khi đặt các trường được yêu cầu vào `Dictionary<string, object?>`, `System.Text.Json` chỉ xuất đúng các khóa có trong từ điển — đúng bản chất chọn trường của GraphQL.
- **Ở máy khách (`JsonElement?`)**: Vì cùng một URL `POST /graphql` trả về nhiều hình dạng JSON khác nhau tùy màn hình (`compactQuery`, `dashboardQuery`, `maxPointsQuery`), máy khách không cần khai báo một DTO cứng cho tất cả. `JsonElement?` đọc linh hoạt cấu trúc JSON trả về sau khi đã kiểm tra `IsSuccessStatusCode` và `Errors`.

### Chọn REST hay GraphQL cho EduSubmit?

EduSubmit **giữ cả hai** và dùng đúng chỗ theo nhu cầu máy khách:
- **REST (`/api/...`)** cho các thao tác cốt lõi có hợp đồng cố định, thao tác ghi/tải tệp, hoặc cần tận dụng bộ nhớ đệm HTTP/CDN (tạo bài tập, nộp bài, đọc trạng thái một lượt nộp).
- **GraphQL (`/graphql`)** cho các màn hình đọc tổng hợp hoặc có nhiều giao diện khác nhau cùng dùng một API (danh sách gọn trên di động để tiết kiệm băng thông, bảng điều khiển giảng viên tổng hợp `submissionCount`, tỉ lệ chấm, sinh viên trễ hạn trong một lượt đi–về).

## Kết quả chạy

Kết quả thực tế khi chạy `Submission.GraphqlClient` kết nối tới `http://localhost:5000`:

```text
Truy van gon cho danh sach bai tap
----------------------------------
{
  "assignments": [
    {
      "id": 1,
      "title": "Bai tap REST API",
      "isOpen": true
    },
    {
      "id": 2,
      "title": "Bai tap SignalR",
      "isOpen": true
    },
    {
      "id": 3,
      "title": "Bai tap GraphQL",
      "isOpen": false
    }
  ]
}

Truy van cho bang dieu khien giang vien
---------------------------------------
{
  "assignments": [
    {
      "id": 1,
      "title": "Bai tap REST API",
      "dueDate": "2026-03-15",
      "submissionCount": 2
    },
    {
      "id": 2,
      "title": "Bai tap SignalR",
      "dueDate": "2026-03-22",
      "submissionCount": 1
    },
    {
      "id": 3,
      "title": "Bai tap GraphQL",
      "dueDate": "2026-03-29",
      "submissionCount": 0
    }
  ]
}

BT1 - Truy van kem truong maxPoints
-----------------------------------
{
  "assignments": [
    {
      "id": 1,
      "title": "Bai tap REST API",
      "maxPoints": 10
    },
    {
      "id": 2,
      "title": "Bai tap SignalR",
      "maxPoints": 10
    },
    {
      "id": 3,
      "title": "Bai tap GraphQL",
      "maxPoints": 10
    }
  ]
}

Truy van loi - truong khong ho tro
----------------------------------
Loi 400: Truong khong ho tro: score. Cac truong ho tro: id, title, description, dueDate, isOpen, maxPoints, submissionCount.

So sanh kich thuoc phan hoi cho man hinh danh sach
--------------------------------------------------
REST    GET  /api/assignments : 640 byte (du moi truong)
GraphQL POST /graphql         : 189 byte (id, title, isOpen)
Giam dung luong               : 70,5%

BT3 - Do hieu nang (10 lan goi id, title)
------------------------------------------
REST    GET  /api/assignments : 6400 byte | 4,01 ms
GraphQL POST /graphql         : 1460 byte | 4,12 ms
```

*Nhận xét BT3*: Tổng dung lượng truyền tải của GraphQL nhỏ hơn **4,38 lần** (`1460` so với `6400` byte) vì không truyền `description`, `dueDate`, `maxPoints` và mảng `submissions`. Thời gian trên cùng máy (`localhost`) gần tương đương nhau (`4,12 ms` vs `4,01 ms`) vì không có độ trễ mạng và GraphQL tốn thêm chi phí phân tích Regex; trên mạng di động chậm, lợi thế giảm byte mới thể hiện rõ thành giảm độ trễ.

## Phá thử

| Thao tác | Dự đoán | Kết quả thật | Giải thích |
| --- | --- | --- | --- |
| `{ assignments { Title } }` | 400 báo trường không hỗ trợ | `400` `"Truong khong ho tro: Title. Cac truong ho tro: id, title, description, dueDate, isOpen, maxPoints, submissionCount."` | Kiểm tra tên trường phân biệt hoa thường (`StringComparer.Ordinal`). |
| `{ assignments { title submissions { status } } }` | 400 báo sai định dạng | `400` `"Truy van can co dang: query { assignments { id title } }."` | Bản tối giản dùng Regex chưa hỗ trợ truy vấn lồng nhiều cấp. |
| `{ assignment(id: 1) { title } }` | 400 báo sai định dạng | `400` `"Truy van can co dang: query { assignments { id title } }."` | Bản tối giản chưa hỗ trợ `assignment(id: ...)` và argument. |
| `{ assignments { id id title } }` | 200, `id` chỉ xuất hiện một lần | `200` `{"data":{"assignments":[{"id":1,"title":"Bai tap REST API"},...]}}` | `ParseAssignmentFields` dùng `.Distinct(StringComparer.Ordinal)` loại trường trùng. |
| Thân `{ "query": "" }` | 400 báo truy vấn rỗng | `400` `"Truy van GraphQL khong duoc rong."` | Chặn ở nấc 1 (`string.IsNullOrWhiteSpace(query)`). |
| Thân `{ "q": "{ assignments { id } }" }` | 400 báo truy vấn rỗng | `400` `"Truy van GraphQL khong duoc rong."` | Sai tên khóa JSON nên `request.Query` nhận `null` và rơi vào nấc 1. |
| `POST /graphql` thiếu `Content-Type: application/json` | 415 Unsupported Media Type | `415 Unsupported Media Type` | Minimal API model binding từ body JSON yêu cầu `application/json`. |
| `GET /graphql?query={assignments{id}}` | 405 Method Not Allowed | `405 Method Not Allowed` | Máy chủ chỉ ánh xạ `MapPost("/graphql", ...)`. |
| Tắt máy chủ rồi chạy `Submission.GraphqlClient` | Máy khách báo lỗi mạng, không sập | In `Loi mang: No connection could be made...` và thoát sạch | `SendGraphqlQueryAsync` bắt `HttpRequestException` thay vì để văng ngoại lệ chưa xử lý. |
