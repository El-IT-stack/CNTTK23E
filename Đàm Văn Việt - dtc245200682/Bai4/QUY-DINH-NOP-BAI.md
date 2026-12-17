# Quy định bổ sung từ ảnh người dùng cung cấp ngày 02/12/2026

Ảnh có tiêu đề “Quy định nộp bài: hai bài thực hành, hai mốc giờ”. Ảnh không ghi ngày áp dụng.

## Cập nhật chính thức từ README repo lớp ngày 02/12/2026

Nguồn: https://github.com/PTUDPTK23/CNTTK23E/blob/main/README.md, đã đọc lại trước khi nộp.

- BookGraphql: trước **12h00 ngày 02/12/2026**.
- EduSubmit: trước **21h00 ngày 02/12/2026**.
- Hạn chót nhận bài: **12h00 ngày 05/12/2026**. Nộp sau hạn đúng hạn nhưng trước hạn chót vẫn được chấm, không được điểm tiêu chí nộp đúng quy cách.
- Dùng **một PR** với tiêu đề `Bai4 - MSSV - Họ tên`, chỉ thay đổi thư mục cá nhân.
- Thang điểm mới ưu tiên hơn bảng trang 64 PDF: chạy đúng **3**, cơ chế GraphQL **3**, xử lý lỗi **2**, thí nghiệm **1**, nộp đúng quy cách **1**.
- BookGraphql và EduSubmit mỗi phần chấm thang 10, điểm Bài 4 bằng trung bình hai phần.

## Trước 12h · BookGraphql

- Đủ 8 bước: máy chủ /graphql và máy khách HttpClient.
- Chạy 3 truy vấn cho 3 kết quả khác nhau.
- Bảng Phá thử: dự đoán trước, chạy sau, ít nhất 4 dòng.
- PI 4.2: **viết tay** 3 truy vấn A, B, C cho BookGraphql mở rộng.
- Nộp thư mục `Bai4/BookGraphql` trong một PR.

## Trước 21h · EduSubmit

- Đủ 8 bước: SimpleGraphqlExecutor.cs và điểm cuối /graphql.
- Danh sách bài tập có submissionCount do resolver tính.
- Client gửi 3 truy vấn: 2 hợp lệ, 1 gây lỗi; đọc errors đúng cách.
- So sánh byte REST và GraphQL cho màn hình danh sách.
- Phá thử **8 ca**, có dự đoán và kết quả thật.
- Nộp thư mục `Bai4/EduSubmit` trong **cùng PR**.

Quy định này ưu tiên hơn đường dẫn GraphqlSubmissionSystem trong PDF: tên solution vẫn là GraphqlSubmissionSystem.slnx, đặt trong thư mục EduSubmit. Khi có PR BookGraphql rồi, cập nhật EduSubmit vào chính nhánh đó, không mở PR thứ hai.

Ảnh viết tay PI 4.2 và ảnh terminal kết quả chạy phải do sinh viên cung cấp; không thay bằng ảnh tự tạo hay ảnh mượn.
