# Hệ thống nộp bài EduSubmit (`GraphqlSubmissionSystem`) — Bài 4: REST và GraphQL

- **Sinh viên:** Lường Thị Giang
- **Mã sinh viên:** DTC245200988
- **Lớp:** CNTTK23E

---

## Phần 2: Hệ thống nộp bài EduSubmit (`GraphqlSubmissionSystem`)

### Bước 1: Khởi tạo Solution và các Project

- Tạo solution `GraphqlSubmissionSystem` gồm 2 project:
  - `Submission.GraphqlApi` (ASP.NET Core Web API đóng vai trò GraphQL & REST Server)
  - `Submission.GraphqlClient` (Console App đóng vai trò ứng dụng khách đo lường dữ liệu)
- Cấu hình dự án và kiểm tra build thành công (`dotnet build`).

\_Bước 1: Tạo solution ![alt text](image.png)

---

### Bước 2: Xây dựng mô hình dữ liệu và khởi tạo dữ liệu mẫu

- Khởi tạo các thực thể nghiệp vụ cốt lõi: `Assignment` (Bài tập) và `Submission` (Bài nộp của sinh viên).
- Nạp sẵn dữ liệu mẫu gồm danh sách các bài tập kèm theo trạng thái mở/đóng (`isOpen`), điểm tối đa (`maxScore`) và danh sách bài nộp lồng bên trong.

\_ Bước 2: Code dữ liệu mẫu hoặc kết quả GET /api/assignments ![alt text](image-1.png)

---

### Bước 3: Cài đặt Endpoint `/graphql` và bộ phân tích truy vấn cơ bản

- Xây dựng `SimpleGraphqlExecutor` để phân tích cú pháp truy vấn dạng `{ assignments { ... } }`.
- Triển khai endpoint `POST /graphql` nhận đối tượng `GraphqlRequest` (`Query`) và trả về dữ liệu định hình động (`ShapeAssignment`) chỉ chứa đúng các trường được yêu cầu.
- Kiểm thử thành công trên `requests.http` với truy vấn cơ bản lấy các trường `id`, `title`, `isOpen`.

\_Bước 3: Chạy truy vấn cơ bản trên endpoint /graphql![alt text](image-2.png)

---

### Bước 4: Xác thực trường hợp lệ và xử lý lỗi `400 Bad Request`

- Cài đặt danh sách trường hợp lệ (`AllowedAssignmentFields`) sử dụng `StringComparer.Ordinal` (phân biệt chữ hoa/thường).
- Bắt lỗi và trả về mã trạng thái `400 Bad Request` kèm thông báo cụ thể khi:
  - Truy vấn rỗng hoặc sai cấu trúc cú pháp (`"Truy van can co dang..."`).
  - Yêu cầu trường không tồn tại trong danh sách cho phép (`"Truong khong ho tro: ..."`).

\_ Bước 4: Kiểm thử bắt lỗi 400 Bad Request![alt text](image-3.png)

---

### Bước 5: Truy vấn dữ liệu phục vụ Dashboard Giảng viên

- Thực hiện truy vấn linh hoạt theo nhu cầu hiển thị của giao diện Giảng viên (lấy đầy đủ các trường thông tin bài tập như `id`, `title`, `description`, `dueDate`, `maxScore`, `isOpen` hoặc kết hợp lọc trường tùy biến).
- Đảm bảo không phải viết thêm nhiều endpoint REST riêng lẻ cho từng màn hình khác nhau.

\_ Bước 5: Kết quả truy vấn phục vụ Dashboard Giảng viên![alt text](image-4.png)

---

### Bước 6: Xây dựng ứng dụng khách `Submission.GraphqlClient`

- Lập trình `Submission.GraphqlClient` sử dụng `HttpClient` để gửi đồng thời yêu cầu tới cả endpoint REST (`GET /api/assignments`) và endpoint GraphQL (`POST /graphql`).
- Tự động tính toán kích thước gói tin phản hồi (tính theo `byte`) và tỷ lệ tiết kiệm băng thông giữa hai kiến trúc.

\_ Bước 6: Code Program.cs của Submission.GraphqlClient![alt text](image-5.png)

---

### Bước 7: Chạy Client & So sánh kích thước phản hồi thực tế (REST vs GraphQL)

- **REST (`GET /api/assignments`):** `598 byte` (luôn trả về toàn bộ thông tin chi tiết của bài tập kèm theo toàn bộ mảng `submissions` gây dư thừa dữ liệu — _Over-fetching_).
- **GraphQL (`POST /graphql`):** `207 byte` (chỉ trả về đúng 3 trường `id`, `title`, `isOpen` phục vụ màn hình danh sách).
- **Kết luận hiệu năng:** GraphQL giúp giảm **`391 byte`**, tiết kiệm **`65.4%`** dung lượng truyền tải mạng so với REST.

\_ Bước 7: Kết quả chạy Terminal Client đo byte![alt text](image-6.png)

---

### Bước 8: Kiểm thử biên giới / Phá thử truy vấn (`requests.http` Ca 6 – Ca 10)

| Thao tác (`requests.http`)                         | Dự đoán                                    | Kết quả thật                                              | Giải thích                                                                     |
| :------------------------------------------------- | :----------------------------------------- | :-------------------------------------------------------- | :----------------------------------------------------------------------------- |
| `{ assignments { Title } }`                        | Lỗi 400 do sai chữ hoa                     | `400 Bad Request` (`"Truong khong ho tro: Title."`)       | Danh sách trường phân biệt chữ hoa/thường (`StringComparer.Ordinal`).          |
| `{ assignments { title submissions { status } } }` | Lỗi 400 vì chưa hỗ trợ lồng cấp            | `400 Bad Request` (`"Truy van can co dang..."`)           | Regex chỉ khớp truy vấn phẳng `{ assignments { ... } }`, chưa hỗ trợ lồng cấp. |
| `{ assignment(id: 1) { title } }`                  | Lỗi 400 vì chưa hỗ trợ tham số             | `400 Bad Request` (`"Truy van can co dang..."`)           | Bộ phân tích cú pháp đơn giản chưa hỗ trợ truyền argument `(id: 1)`.           |
| `{ assignments { id id title } }`                  | Thành công 200, trường `id` chỉ hiện 1 lần | `200 OK` (trả về đúng 2 khóa `id`, `title`)               | Hàm `ParseAssignmentFields` dùng `.Distinct()` nên tự loại bỏ trường trùng.    |
| `POST /graphql` với thân `{"q": "..."}`            | Lỗi 400 vì sai tên thuộc tính JSON         | `400 Bad Request` (`"Truy van GraphQL khong duoc rong."`) | `GraphqlRequest` ánh xạ khóa `Query`; gửi `"q"` khiến `Query` bị `null`.       |

\_ Bước 8: Kết quả chạy các ca phá thử![alt text](image-7.png)
