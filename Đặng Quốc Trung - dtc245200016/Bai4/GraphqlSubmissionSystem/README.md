# EduSubmit GraphQL – GraphqlSubmissionSystem

Thông báo lớp gọi phần thực hành là **EduSubmit**, còn tài liệu dùng tên solution
kỹ thuật **GraphqlSubmissionSystem**. Dự án giữ tên kỹ thuật để thuận tiện chấm
bài; không tạo bản source thứ hai và không sửa EduSubmit của Bài 3.

## Mô hình và lược đồ

Một `Assignment` có nhiều `Submission`. Ba bài tập mẫu có lần lượt 2, 1 và 0
lượt nộp. `submissionCount` không được lưu cứng: resolver tính bằng
`assignment.Submissions.Count`. BT1 thêm `maxPoints` với giá trị 10, 10, 20.
SDL nằm ở `schema.graphql`.

Năm quyết định thiết kế:

1. Màn hình sinh viên cần `id`, `title`, `isOpen`; dashboard giảng viên cần
   `id`, `title`, `dueDate`, `submissionCount`.
2. `Assignment` chứa thông tin bài tập và danh sách nhiều `Submission`; mỗi
   submission có mã sinh viên và trạng thái.
3. Điểm vào GraphQL là `Query.assignments`, gọi qua `POST /graphql`.
4. Resolver lấy thuộc tính thường từ record, định dạng `dueDate` thành
   `yyyy-MM-dd`, đếm `Submissions.Count` và đọc `MaxPoints` cho BT1.
5. Query rỗng, sai dạng hoặc trường lạ trả HTTP 400 với `errors`; query hợp lệ
   trả HTTP 200 với `data`. Regex tối giản chưa hỗ trợ đầy đủ GraphQL.

## Build và chạy

Từ thư mục `Bai4`:

```powershell
dotnet build "GraphqlSubmissionSystem/GraphqlSubmissionSystem.slnx" --tl:off
dotnet run --project GraphqlSubmissionSystem/src/Submission.GraphqlApi --urls http://localhost:5000
```

Terminal thứ hai:

```powershell
dotnet run --project GraphqlSubmissionSystem/src/Submission.GraphqlClient -- http://localhost:5000
```

Mở `requests.http` bằng REST Client trong VS Code để chạy từng ca. Lần xác minh
ngày 02/12/2026: solution build thành công, 0 warning, 0 error; cả API và client
đã chạy thật tại cổng 5000.

## Kết quả client thực tế

- Màn hình sinh viên: HTTP 200, ba bài tập chỉ có `id`, `title`, `isOpen`.
- Dashboard: HTTP 200; `submissionCount` lần lượt là **2, 1, 0**.
- Query `score`: HTTP 400, `Truong khong ho tro: score`; client không crash.
- BT1 `maxPoints`: HTTP 200, giá trị lần lượt là **10, 10, 20**.
- Khi API tắt: client báo `connection refused` có kiểm soát và trả exit code 1.

Client kiểm tra `errors` trước `data`, vì phản hồi lỗi không có dữ liệu sử dụng
được. `JsonElement` phù hợp do selection set làm hình dạng JSON thay đổi. API
dùng `Dictionary<string, object?>` để resolver chỉ tạo đúng trường được hỏi.

## So sánh byte thực tế

Cùng màn hình sinh viên, client đọc body thành `byte[]` nên số đo là số byte
UTF-8 thực tế, không phải số giả hoặc `Content-Length` ước lượng.

| Phản hồi | Số byte thực tế |
|---|---:|
| REST `GET /api/assignments` | 661 |
| GraphQL `id title isOpen` | 189 |
| Mức giảm | 71,41% |

Công thức: `(661 - 189) / 661 * 100 = 71,41%`. REST trả description,
dueDate, maxPoints và toàn bộ submissions dù màn hình không cần; GraphQL chỉ
trả ba trường đã chọn. Ít byte có thể giảm truyền tải nhưng không đồng nghĩa
mọi truy vấn GraphQL luôn nhanh hơn: parser, resolver, cơ sở dữ liệu, cache và
độ trễ mạng vẫn ảnh hưởng thời gian.

## Bảng phá thử tám ca

Dự đoán được xác định trước khi chạy; kết quả thực tế dưới đây lấy từ API thật.

| Thao tác | Dự đoán trước | Kết quả chạy thực tế | Giải thích |
|---|---|---|---|
| 1. `Title` | 400 | 400, `Truong khong ho tro: Title` | Tên trường phân biệt hoa thường. |
| 2. `submissions { status }` | 400 | 400, sai dạng | Regex `[^{}]*` không phân tích selection lồng. |
| 3. `assignment(id: 1)` | 400 | 400, sai dạng | Chưa hỗ trợ argument và root số ít. |
| 4. `id id title` | 200, một khóa `id` | 200, mỗi object có một `id` | `Distinct(StringComparer.Ordinal)` loại trùng. |
| 5. `banana` kèm `assignments` | 200, bỏ qua `banana` | 200, chỉ trả `assignments` | Đây là giới hạn Regex, không phải GraphQL chuẩn. |
| 6. POST thiếu Content-Type | 415 | 415 | Minimal API không bind body JSON từ media type không đúng. |
| 7. GET `/graphql?query=...` | 405 | 405 | Chỉ ánh xạ POST cho `/graphql`. |
| 8. Body dùng khóa `q` | 400 | 400, query rỗng | `GraphqlRequest.Query` nhận null vì thiếu khóa đúng tên. |

Các ca cơ bản cũng đã chạy: `GET /` 200, REST 200, query sinh viên 200,
dashboard 200, `score` 400 và query rỗng 400.

## Bài tập vận dụng

### BT1 – maxPoints

`maxPoints` đã được thêm vào record, dữ liệu mẫu, SDL, danh sách trường hỗ trợ,
`ShapeAssignment` và `requests.http`. Query xác minh:

```graphql
query {
  assignments {
    id
    title
    maxPoints
  }
}
```

### BT2 – vì sao nested query cần parser đệ quy?

Selection set có thể chứa selection set con ở độ sâu bất kỳ. Regex đang dùng
dừng khi gặp `{` hoặc `}`, nên không thể biết dấu đóng thuộc cấp nào. Parser
đúng phải token hóa rồi xây AST đệ quy: mỗi field có thể có arguments,
directives và một selection set con; validator sau đó đối chiếu từng node với
schema. Vì vậy bản học tập chủ động trả 400 cho nested query.

### BT3 – so sánh 10 lần

Để mở rộng thí nghiệm, gọi REST và GraphQL xen kẽ 10 lần bằng cùng `HttpClient`;
mỗi lần dùng `Stopwatch`, đọc hết body thành byte, cộng tổng byte và tổng thời
gian. Nên warm-up trước, giữ cùng máy chủ/dữ liệu, ghi cả trung bình và độ lệch.
Bài hiện tại chỉ công bố phép đo byte một lần đã thực thi, không bịa số thời
gian 10 lần chưa đo.

### BT4 – SDL dashboard giảng viên

```graphql
type TeacherDashboardItem {
  assignmentId: ID!
  title: String!
  submissionCount: Int!
  gradedRate: Float!
  lateStudents: [String!]!
}

extend type Query {
  teacherDashboard: [TeacherDashboardItem!]!
}
```

`gradedRate` được resolver tính từ số submission trạng thái `graded`; danh sách
`lateStudents` cần so sánh thời điểm nộp với hạn và vì vậy mô hình thật phải bổ
sung timestamp cho submission.

## REST, GraphQL và giới hạn

REST phù hợp cho tài nguyên ổn định, tải file, cache HTTP/CDN đơn giản hoặc
endpoint có hình dạng cố định. GraphQL phù hợp khi nhiều màn hình cần các tổ
hợp trường khác nhau và muốn giảm over-fetching/under-fetching. Không nên xóa
REST khi thêm GraphQL: `/api/assignments` vẫn hữu ích cho tích hợp cũ và phép
so sánh; hai kiểu API có thể cùng tồn tại.

Regex chỉ phù hợp để quan sát cơ chế chọn trường. Hệ thống thật nên dùng Hot
Chocolate hoặc GraphQL.NET để có schema type-safe, parser AST, variable,
fragment, mutation, validation, authorization, DataLoader và chuẩn lỗi.

## Minh chứng kiểm thử thực tế

Ảnh chụp ghi lại build, máy chủ, các truy vấn, `submissionCount`, `maxPoints`,
số byte REST/GraphQL và tám tình huống phá thử. [Xem 10 ảnh EduSubmit](../README.md#edusubmit).
