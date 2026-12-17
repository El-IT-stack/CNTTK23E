# EduSubmit

## Chạy bài bằng .NET 10

Từ thư mục `EduSubmit`, chạy máy chủ ở cửa sổ thứ nhất và máy khách ở cửa sổ thứ hai.

```powershell
dotnet run --project src/Submission.GraphqlApi
```

```powershell
dotnet run --project src/Submission.GraphqlClient
```

Máy chủ nghe tại `http://localhost:5300`. Mở [requests.http](requests.http) để chạy riêng từng yêu cầu.

## Thiết kế

1. Sinh viên cần id, title và isOpen. Giảng viên cần id, title, dueDate và submissionCount.
2. Mỗi Assignment chứa nhiều Submission. dueDate là ngày, isOpen là giá trị logic, maxPoints là số nguyên.
3. Máy khách gửi JSON chứa chuỗi query tới `POST /graphql`, chọn trường dưới gốc `assignments`.
4. Resolver lấy thuộc tính bài tập, xuất ngày theo yyyy-MM-dd và đếm số phần tử của Submissions khi có yêu cầu submissionCount. Máy chủ dùng Dictionary để tạo đúng các khóa được hỏi. Máy khách dùng JsonElement để đọc hai hình dạng dữ liệu mà không cần một DTO cho từng màn hình.
5. Máy chủ kiểm tra truy vấn rỗng, cấu trúc và tên trường trước khi gọi resolver. Máy khách đọc mã HTTP và kiểm tra errors trước khi in data.

## Kết quả chạy

![Danh sách bài tập dành cho sinh viên với trạng thái mở của từng bài](anh/danh-sach-sinh-vien.png)

![Số lượt nộp trên bảng điều khiển giảng viên, lỗi truy vấn score và số byte REST so với GraphQL](anh/bang-dieu-khien.png)

Danh sách sinh viên trả HTTP 200 với 3 bài tập. Bảng điều khiển trả HTTP 200 với số lượt nộp lần lượt là 2, 1 và 0. Truy vấn score trả HTTP 400. Truy vấn maxPoints trả 100, 80 và 60 theo thứ tự mã bài.

## Phá thử

| Thao tác | Dự đoán trước khi chạy | Kết quả thực tế | Giải thích |
|---|---|---|---|
| Chọn Title | 400 | 400, lỗi trường Title | Tên trường phân biệt hoa thường. |
| Truy vấn một bản ghi theo id | 400 | 400, lỗi dạng truy vấn | Bộ thực thi chỉ nhận danh sách trường phẳng dưới một trường gốc. |
| Bỏ Content-Type | 415 | 415, yêu cầu application/json | Máy chủ kiểm tra kiểu nội dung trước khi đọc JSON. |
| Gọi GET /graphql | 405 | 405, thân rỗng | Điểm cuối GraphQL chỉ nhận POST. |
| Chọn submissions { status } | 400 | 400, lỗi dạng truy vấn | Bản thực hành chưa hỗ trợ trường lồng. |
| Chọn id id title | 200 | 200, mỗi bài chỉ có id và title | Distinct loại trường trùng. |
| Thêm gốc banana trước assignments | 400 | 400, lỗi dạng truy vấn | Biểu thức kiểm tra toàn bộ chuỗi nên từ chối gốc thừa. |
| Gửi khóa q thay cho query | 400 | 400, thông báo truy vấn rỗng | Thuộc tính Query không nhận được giá trị. |

## So sánh REST và GraphQL cho EduSubmit

Trên cùng 3 bài tập, GET /api/assignments gửi 579 byte JSON. POST /graphql chọn id, title, isOpen gửi 175 byte, tính cả lớp bọc data. Máy khách đếm byte của thân phản hồi, không tính header và nội dung yêu cầu. GraphQL giảm 404 byte (69,8%) trong phép đo này vì REST còn gửi mô tả, hạn nộp, điểm tối đa và các lượt nộp. Với hai màn hình cần hai tập trường khác nhau, GraphQL cho phép dùng chung một điểm cuối. REST phù hợp cho tác vụ cần toàn bộ bản ghi theo cấu trúc cố định.
