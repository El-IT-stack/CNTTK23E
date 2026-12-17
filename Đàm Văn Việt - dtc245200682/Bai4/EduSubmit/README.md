# EduSubmit GraphQL

Đàm Văn Việt – dtc245200682  
Email: dtc245200682@ictu.edu.vn  
Ngày thực hành: 02/12/2026

## Chạy chương trình

Cần .NET SDK 10. Mở terminal tại thư mục Bai4:

```powershell
dotnet build EduSubmit/GraphqlSubmissionSystem.slnx
```

Mở hai terminal và chạy máy chủ trước:

```powershell
# Terminal 1
dotnet run --project EduSubmit/src/Submission.GraphqlApi --no-launch-profile --urls http://localhost:5000
# Terminal 2
dotnet run --project EduSubmit/src/Submission.GraphqlClient -- http://localhost:5000
```

Nếu API của bài trước còn chạy ở cổng 5000 thì dừng trước khi chạy bài này.

## Các bước thực hiện

1. Tạo solution GraphqlSubmissionSystem và hai project API, Client.
2. Tạo Assignment, Submission và dữ liệu 3 bài tập mẫu.
3. Thêm POST /graphql, tạo một SimpleGraphqlExecutor dùng chung cho các request.
4. Kiểm tra query rỗng, sai cú pháp và trường không có trong lược đồ.
5. Viết resolver chọn trường, định dạng dueDate và đếm submissionCount.
6. Viết client gửi hai truy vấn hợp lệ và một truy vấn lỗi score.
7. So sánh số byte REST, GraphQL và đo 10 lần gọi mỗi loại.
8. Chạy requests.http, ghi dự đoán và kết quả của các ca phá thử.

Màn hình sinh viên lấy id, title, isOpen. Màn hình giảng viên lấy id, title, dueDate, submissionCount. Cả hai gửi tới POST /graphql và dùng cùng danh sách bài tập trong bộ nhớ.

Resolver tính submissionCount bằng số phần tử trong Submissions. Dictionary chứa các khóa được hỏi; client dùng JsonElement để đọc data và kiểm tra mã HTTP, errors trước khi hiển thị kết quả. Lược đồ của chương trình nằm ở [schema.graphql](schema.graphql).

GET /api/assignments trả toàn bộ dữ liệu để so sánh với GraphQL. Bản này có thêm truy vấn lồng của BT2, chưa hỗ trợ argument, variable, alias và mutation.

## Kết quả chạy

Build không có lỗi hoặc cảnh báo. Client tự kết thúc sau khi chạy:

| Truy vấn | HTTP | Kết quả |
|---|---:|---|
| Danh sách sinh viên | 200 | Có id, title, isOpen; trạng thái mở lần lượt true, true, false. |
| Bảng bài tập giảng viên | 200 | Có id, title, dueDate, submissionCount; số lượt nộp 2, 1, 0. |
| Hỏi thêm score | 400 | data=null, errors báo trường score không được hỗ trợ. |
| BT1: lấy maxPoints | 200 | Giá trị 10, 10, 20. |
| BT2: lấy submissions | 200 | Trả studentCode, status; bài thứ ba có danh sách rỗng. |

[Requests.http](requests.http) · [Log build](../evidence/build-edu.txt) · [Log client](../evidence/client-edu.txt)

### Số byte phản hồi

Đo body UTF-8 của phản hồi cho cùng 3 bài tập, không tính header:

| Request | Byte |
|---|---:|
| REST GET /api/assignments | 639 |
| GraphQL lấy id, title, isOpen | 189 |

GraphQL giảm 70,42% số byte trong lần đo này.

### Đo 10 lần gọi

Sau một lần warm-up cho mỗi đường dẫn, client gọi tuần tự 10 lần và đo bằng Stopwatch:

| Loại | Tổng byte | Tổng thời gian |
|---|---:|---:|
| REST | 6390 | 10,661 ms |
| GraphQL lấy id, title | 1460 | 8,143 ms |

Số đo trên localhost ngày 02/12/2026. Thời gian có thể khác giữa các lần chạy.

## Phá thử

| Thao tác | Dự đoán | Kết quả chạy | Giải thích |
|---|---|---|---|
| Hỏi trường Title | 400 | 400, lỗi Title | Tên trường phân biệt hoa thường. |
| `{ assignments { title submissions { studentCode status } } }` | 200 | 200, trả các trường con | Parser đệ quy đã hỗ trợ BT2. |
| `{ assignment(id: 1) { title } }` | 400 | 400, lỗi cú pháp | Chưa hỗ trợ argument và trường gốc assignment. |
| `{ assignments { id id title } }` | 200, một khóa id | 200, chỉ có id và title | Các trường trùng được gộp lại. |
| `query { banana { id } assignments { id } }` | 400 | 400, báo root banana | Parser kiểm tra toàn bộ query. |
| POST thiếu Content-Type | 415 | 415, body rỗng | Model binding từ chối trước khi gọi executor. |
| GET /graphql | 405 | 405, Allow: POST | Chỉ khai báo POST. |
| Gửi khóa q thay cho query | 400 | 400, khong duoc rong | Thuộc tính Query nhận null. |

[Dự đoán ban đầu](../THIET-KE.md) · [Kết quả HTTP](../evidence/results.json)

Hai ca truy vấn lồng và root banana có kết quả khác bản Regex trong đề vì chương trình đã dùng parser đệ quy. Khi tắt API, client báo lỗi kết nối và thoát với exit 1; [log chạy](../evidence/offline-edu.txt).

## Bài tập cuối chương

- **BT1:** thêm maxPoints vào record, dữ liệu mẫu, danh sách trường hỗ trợ và resolver. Request E11 và client trả các giá trị 10, 10, 20.
- **BT2:** dùng GraphqlParser đọc tập chọn lồng, ShapeSubmission lấy các trường của lượt nộp. E12, E13, E21 kiểm tra truy vấn lồng, trường con sai và tập chọn trùng.
- **BT3:** đo byte và thời gian của 10 lần gọi REST, GraphQL như bảng trên.
- **BT4:** viết [lược đồ dashboard](../exercises/dashboard.graphql) gồm submissionCount, gradedRate và lateStudents. Phần này chỉ viết SDL theo yêu cầu đề.

Trong BT4, gradedRate bằng số lượt graded chia tổng lượt, trả 0 nếu chưa có lượt nộp. Để tính lateStudents cần thêm danh sách sinh viên và thời điểm nộp, nên chưa tính từ dữ liệu mẫu.
