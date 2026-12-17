# Thiết kế trước triển khai · 02/12/2026

Nguồn: Bai4_REST-va-GraphQL.pdf, trang 28, 52, 64.

1. Màn hình SV lấy id, title, isOpen; GV lấy id, title, dueDate, submissionCount. BT1 thêm maxPoints; BT2 lấy submissions { studentCode status }.
2. Assignment có nhiều Submission; ID là int nội bộ, dueDate xuất yyyy-MM-dd. Book có id, title, author, year, genre.
3. POST /graphql: Query.books ở BookGraphql; Query.assignments ở EduSubmit. GET / giới thiệu dịch vụ; EduSubmit thêm GET /api/assignments để đo byte cùng kho dữ liệu.
4. Dictionary chỉ chứa khóa được chọn; submissionCount đếm danh sách. Executor EduSubmit tạo một lần; dữ liệu chỉ đọc trong bài này.
5. Query rỗng, cú pháp sai, trường lạ → 400 + data=null + errors. Client xử lý HTTP, errors, JSON sai, timeout và lỗi mạng. BT2 dùng parser đệ quy thay Regex; không bổ sung argument/variable/mutation vào API vì phần LoiGiai là tham khảo.

## Dự đoán trước khi chạy

| Thao tác | Dự đoán |
|---|---|
| Book { books { Title } } | 400, trường phân biệt hoa thường |
| Book { book(id: 3) { title } } | 400, ngoài dạng Regex hỗ trợ |
| Query rỗng | 400, lỗi kiểm tra đầu vào |
| GET /graphql | 405, chỉ MapPost |
| POST không Content-Type | 415, model binding từ chối |
| Client khi API tắt | Báo lỗi mạng, exit 1 |
| Edu { assignments { id score } } | 400, score ngoài lược đồ |
| Edu { assignments { title submissions { status } } } | 200 sau BT2, kiểm tra khóa con |
| Edu { assignment(id: 1) { title } } | 400, chưa cài argument |
| Edu { assignments { id id title } } | 200, khóa trùng gộp lại |
| Edu query { banana { id } assignments { id } } | 400, parser BT2 kiểm tra cả tài liệu |
| Edu { assignments { id } (thiếu ngoặc cuối) | 400, parser phát hiện kết thúc sớm |

Không dùng lại con số byte/thời gian mẫu trong PDF; đo phản hồi thực tế khi chạy. Ảnh minh chứng phải là ảnh terminal thật do sinh viên chụp.
