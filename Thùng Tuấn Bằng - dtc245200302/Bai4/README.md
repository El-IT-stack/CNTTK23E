# Bài 4: Xây dựng và kiểm thử GraphQL API (EduSubmit)

- **Họ và tên:** Thùng Tuấn Bằng
- **MSSV:** DTC245200302

## 1. Thiết kế kiến trúc & Giải thích kỹ thuật

### Trả lời 5 câu hỏi thiết kế cho EduSubmit
1. **Giảm tải dữ liệu (Over-fetching):** Thay vì trả về toàn bộ thông tin chi tiết của bài nộp như REST (`GET /api/submissions`), GraphQL cho phép Client chỉ định đúng các trường cần hiển thị (ví dụ chỉ lấy `id`, `studentName`, `score` ở màn hình danh sách), giúp giảm đáng kể kích thước gói tin.
2. **Gom dữ liệu (Under-fetching):** Client có thể lấy đồng thời nhiều thông tin liên quan trong một lần gọi duy nhất tới endpoint `/graphql` thay vì phải gửi nhiều request nối tiếp.
3. **Kiểm soát trường hợp lệ (Schema Validation):** Bộ thực thi kiểm tra chặt chẽ danh sách trường Client yêu cầu (phân biệt chữ hoa/thường) và trả về HTTP `400 Bad Request` kèm thông báo lỗi rõ ràng nếu yêu cầu trường không được hỗ trợ.
4. **Dễ mở rộng giao diện:** Khi giao diện Web hoặc Mobile thay đổi nhu cầu hiển thị dữ liệu, phía Client chỉ cần sửa câu truy vấn mà không cần Backend phải tạo thêm nhiều phiên bản endpoint mới.
5. **Tách biệt truy vấn và thao tác dữ liệu:** Dùng `query` để đọc dữ liệu linh hoạt và `mutation` cho các thao tác làm thay đổi trạng thái dữ liệu.

### Lý do lựa chọn cấu trúc dữ liệu & Kiến trúc lai (Hybrid)
- **Dùng `Dictionary<string, object?>` ở Server:** Vì tập hợp các trường (`fields`) mà Client yêu cầu thay đổi linh hoạt theo từng câu truy vấn GraphQL, việc dùng `Dictionary<string, object?>` cho phép Server dựng đối tượng JSON động chỉ chứa đúng các khóa (key) được yêu cầu thay vì phải định nghĩa hàng chục lớp DTO cố định.
- **Dùng `JsonElement` ở Client:** Phản hồi từ GraphQL có cấu trúc lồng nhau và thay đổi tùy theo truy vấn (`data` hoặc `errors`). `JsonElement` cho phép Client đọc trực tiếp và an toàn từng thuộc tính JSON động mà không bắt buộc ánh xạ cứng vào một model cố định.
- **Kết hợp REST và GraphQL:** Sử dụng **REST** cho các thao tác CRUD chuẩn, tải tệp bài nộp hoặc tận dụng HTTP Caching; kết hợp **GraphQL** cho các màn hình tổng hợp, lọc trường dữ liệu linh hoạt để tối ưu băng thông.

## 2. Bảng kiểm thử phá vỡ hệ thống (Breaking Tests)

| Thao tác | Dự đoán | Kết quả thật | Giải thích |
| :--- | :--- | :--- | :--- |
| Truy vấn trường hợp lệ (`id`, `studentName`, `score`) | HTTP `200 OK`, trả về đúng 3 trường đã chọn | HTTP `200 OK`, dữ liệu chỉ gồm `id`, `studentName`, `score` | Bộ định hình dữ liệu lọc đúng các trường có trong danh sách cho phép |
| Yêu cầu trường không tồn tại (`scoreDetail`) | HTTP `400 Bad Request`, báo lỗi trường không hợp lệ | HTTP `400 Bad Request`, trả về mảng `errors` báo trường không hỗ trợ | Server từ chối truy vấn ngay ở bước kiểm tra tên trường để tránh rò rỉ hoặc lỗi runtime |
| Viết sai hoa/thường tên trường (`Title` thay vì `title`) | HTTP `400 Bad Request`, báo lỗi sai tên trường | HTTP `400 Bad Request` kèm thông báo liệt kê các trường hợp lệ | GraphQL phân biệt chữ hoa và chữ thường (case-sensitive) |
| Gửi truy vấn rỗng (`"query": ""`) | HTTP `400 Bad Request`, báo thiếu nội dung truy vấn | HTTP `400 Bad Request`, trả về thông báo câu truy vấn không được rỗng | Server kiểm tra đầu vào trước khi phân tích cú pháp (parse) |

## 3. Hình ảnh minh họa kết quả thực hiện

![Bài tập viết tay P1.4.2](anh/1796184729311_196296672224581285_3025376738002204896_ee3c10649023c6f20b544f8dcd55b31f.jpg)