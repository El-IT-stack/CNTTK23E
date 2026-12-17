# EduSubmit GraphQL - Bài 4

Lưu Quang Lực - dtc245200349. Mã nằm trong `GraphqlSubmissionSystem/`, giữ tên solution và project theo giáo trình. Đây là lát cắt Bài 4 độc lập, dữ liệu mẫu trong bộ nhớ; không thay đổi dự án Bài 2 hoặc Bài 3.

## Chạy

Tại thư mục EduSubmit:

```powershell
dotnet build GraphqlSubmissionSystem/GraphqlSubmissionSystem.slnx -m:1 --tl:off
dotnet run --no-build --no-launch-profile --project GraphqlSubmissionSystem/src/Submission.GraphqlApi --urls http://localhost:5000
```

Terminal thứ hai:

```powershell
dotnet run --no-build --project GraphqlSubmissionSystem/src/Submission.GraphqlClient -- http://localhost:5000 --benchmark
```

Hoặc nhấn `Chay-EduSubmit.cmd` ở thư mục Bai4. Nếu cổng 5000 đang có Bài 2/3, dừng server đó hoặc đổi cổng đồng thời ở máy chủ, máy khách và requests.http. Script không tự tắt tiến trình đang chiếm cổng.

## Năm câu hỏi thiết kế

1. **Trường nào:** danh sách sinh viên lấy id/title/isOpen; dashboard giảng viên lấy id/title/dueDate/submissionCount. BT1 bổ sung maxPoints.
2. **Kiểu/quan hệ:** Assignment có nhiều Submission; SDL trong `GraphqlSubmissionSystem/schema.graphql`. Record Assignment còn chứa Submissions phục vụ lưu trữ/REST; bản GraphQL cơ bản không cho chọn danh sách lồng này.
3. **Điểm vào:** POST `/graphql` với `{ "query": "..." }`; GET `/api/assignments` để đối chiếu REST; GET `/` giới thiệu.
4. **Resolver:** đọc thuộc tính, dueDate định dạng yyyy-MM-dd; submissionCount đếm Submissions.Count, không lưu số đếm riêng. BT1 thêm maxPoints vào record, dữ liệu, supported fields, switch và SDL.
5. **Lỗi:** rỗng/sai dạng/trường lạ trả HTTP 400 và errors. GET /graphql trả 405; thiếu Content-Type JSON trả 415 tại model binding, có thể không có thân errors. `[JsonIgnore]` giữ HasErrors nội bộ.

**Dictionary và JsonElement:** Dictionary quyết định chính xác các khóa JSON sau khi validate; JsonElement ở máy khách đọc hình dạng do truy vấn chọn. Không gọi EnsureSuccessStatusCode trước khi đọc errors của các truy vấn demo. Lỗi HTTP in ra rồi kết thúc ca; lỗi mạng, timeout hoặc JSON được bắt ở ngoài, không sập với stack trace.

**REST hay GraphQL:** giữ REST cho tạo/nộp bài, tài nguyên có hợp đồng ổn định và cache HTTP; thêm GraphQL khi nhiều màn hình cần các tập trường khác nhau. Cả hai là request-response. GraphQL giảm over-fetching, nhưng parser/resolver tốn CPU, cần giới hạn độ sâu/độ phức tạp khi mở rộng. Không suy ra nhanh hơn chỉ từ số byte.

## Kết quả chạy ngày 02/12/2026

Build 0 lỗi, 0 cảnh báo. Hai truy vấn hợp lệ trả đúng khóa; submissionCount lần lượt 2/1/0; truy vấn score trả 400. BT1 maxPoints trả 10/10/20. Máy khách xử lý server tắt bằng thông báo lỗi và exit code 1.

[Log máy khách và benchmark](../evidence/edu-client.txt) · [Kết quả HTTP JSON](../evidence/results.json) · [Số byte](../evidence/bytes.json).

| Phép đo | REST | GraphQL |
|---|---:|---:|
| Một phản hồi danh sách (id/title/isOpen) | 624 byte | 189 byte |
| 10 phản hồi, chọn id/title | 6240 byte | 1460 byte |

Đo byte của **thân phản hồi UTF-8**, gồm envelope data/errors của GraphQL; không tính HTTP headers, thân request, TLS hay nén. Dữ liệu REST có thêm maxPoints nên khác số mẫu 596/207 trong slide. Lần đo localhost lưu trong log: không coi thời gian là benchmark mạng Internet, không kết luận GraphQL luôn nhanh hơn.

## Tám ca Phá thử

Dự đoán được ghi trong [predictions.json](../evidence/predictions.json) trước khi chạy; kết quả lấy từ HTTP thật, không sao chép cột kết quả của slide.

| Thao tác | Dự đoán trước khi chạy | Kết quả chạy thật | Giải thích |
|---|---|---|---|
| `{ assignments { Title } }` | HTTP 400 | HTTP 400: Truong khong ho tro: Title. | So sanh truong Ordinal |
| `{ assignments { title submissions { status } } }` | HTTP 400 | HTTP 400: Truy van can co dang: query { assignments { id title } }. | Regex khong hieu selection long |
| `{ assignment(id: 1) { title } }` | HTTP 400 | HTTP 400: Truy van can co dang: query { assignments { id title } }. | Khong co resolver assignment(id) |
| `{ assignments { id id title } }` | HTTP 200 | HTTP 200: {"assignments":[{"id":1,"title":"Bai tap REST API"},{"id":2,"title":"Bai tap SignalR"},{"id":3,"title":"Bai tap GraphQL" | Distinct loai trung |
| `query { banana { id } assignments { id } }` | HTTP 200 | HTTP 200: {"assignments":[{"id":1},{"id":2},{"id":3}]} | Regex chi tim assignments va bo qua goc khac; gioi han ban hoc tap |
| Thieu Content-Type | HTTP 415 | HTTP 415 | Model binding can JSON |
| GET graphql | HTTP 405 | HTTP 405 | Chi MapPost |
| Sai khoa q | HTTP 400 | HTTP 400: Truy van GraphQL khong duoc rong. | Query null khi khong co khoa query |


## Bài tập bổ sung và giới hạn

- BT1 maxPoints: đã cài và kiểm tra trong requests.http ca 14.
- BT3: máy khách `--benchmark` gọi 10 lần mỗi kiểu, tổng byte và thời gian thực nằm trong log.
- BT4: [dashboard-design.graphql](dashboard-design.graphql) là thiết kế SDL, chưa cài resolver; ghi rõ thiếu dữ liệu thời gian nộp/đăng ký để tính lateStudents.
- BT2 truy vấn lồng: chưa mở rộng parser; bản cơ bản cố ý giữ hành vi lỗi đúng thí nghiệm. Argument, variable, alias và mutation cũng chưa cài. Không trình bày những mục này như chức năng đã chạy.
- Regex có thể bỏ qua banana và thiếu ngoặc ngoài; supported fields không phải schema validator hoàn chỉnh. Hệ thống thật cần thư viện GraphQL chuẩn. Lỗi mẫu là mảng chuỗi, không phải errors theo specification đầy đủ.

## Ảnh minh chứng

Ảnh chụp VS Code đang mở bản tóm tắt kết quả thật; dữ liệu đầy đủ có trong log gốc và results.json.

![Hai truy vấn, errors và số byte](../evidence/edu-queries.jpg)

![Tám ca Phá thử](../evidence/edu-faults.jpg)

![Build hai solution](../evidence/build.jpg)
