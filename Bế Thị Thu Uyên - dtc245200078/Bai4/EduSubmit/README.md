# Báo cáo thực hành Bài 4: Xây dựng API GraphQL với .NET

- **Sinh viên thực hiện:** Bế Thị Thu Uyên
- **Mã sinh viên:** DTC245200078
- **Lớp:** CNTT K23E

---
## Phần 2: Áp dụng vào EduSubmit (`GraphqlSubmissionSystem`)

### 1. Lệnh biên dịch và chạy thực tế
```powershell
# Biên dịch toàn bộ solution
cd GraphqlSubmissionSystem
dotnet build

# Terminal 1: Chạy máy chủ EduSubmit GraphQL API (cổng 5000)
dotnet run --project src/Submission.GraphqlApi

# Terminal 2: Chạy máy khách gửi 3 truy vấn & đo kích thước byte REST vs GraphQL
dotnet run --project src/Submission.GraphqlClient
```

### 2. Thiết kế (5 câu hỏi trước khi lập trình)
1. **Màn hình cần trường nào?** Danh sách bài tập cho sinh viên chỉ cần `id`, `title`, `isOpen`. Bảng điều khiển cho giảng viên cần `id`, `title`, `dueDate`, `maxPoints`, `submissionCount`.
2. **Kiểu và quan hệ là gì?** Kiểu `Assignment { id, title, description, dueDate, isOpen, maxPoints, submissionCount }`; một `Assignment` có danh sách nhiều `Submission`.
3. **Điểm vào ở đâu?** Trường gốc `Query.assignments` thông qua một điểm cuối duy nhất `POST /graphql`.
4. **Resolver lấy dữ liệu từ đâu?** 6 trường đọc thẳng thuộc tính (`dueDate` định dạng chuỗi `yyyy-MM-dd`); riêng `submissionCount` là trường tính toán động bằng `Submissions.Count`.
5. **Lỗi và giới hạn?** Truy vấn rỗng, sai cú pháp hoặc yêu cầu trường không hỗ trợ trả về HTTP `400` kèm mảng `errors`; truy vấn hợp lệ trả về HTTP `200` kèm `data`.

### 3. Giải thích kỹ thuật
* **Vì sao dùng `Dictionary<string, object?>` ở máy chủ và `JsonElement` ở máy khách?**
  * Ở máy chủ: Hình dạng dữ liệu trả về thay đổi động theo từng truy vấn của khách (lúc 3 trường, lúc 5 trường). Dùng `Dictionary<string, object?>` giúp chỉ thêm đúng các khóa được yêu cầu vào JSON, tránh dư thừa trường mang giá trị `null`.
  * Ở máy khách: Vì cấu trúc của `data` thay đổi theo từng màn hình nên dùng `JsonElement?` để đọc linh hoạt mọi cấu trúc JSON trả về mà không cần tạo nhiều lớp DTO cứng nhắc.
* **Khi nào chọn REST, khi nào chọn GraphQL cho EduSubmit?**
  * Chọn **REST** cho các thao tác CRUD cốt lõi, tải tệp bài nộp, hoặc các điểm cuối cần tận dụng bộ nhớ đệm HTTP.
  * Chọn **GraphQL** cho các màn hình tổng hợp (như bảng điều khiển giảng viên, ứng dụng di động mạng chậm) cần gom dữ liệu từ nhiều thực thể trong một lượt gọi và giảm dung lượng dữ liệu thừa.

### 4. Tiến trình thực hiện & Đo kích thước phản hồi (`EduSubmit`)

* **Bước 1 & Bước 2:** Tạo solution `GraphqlSubmissionSystem` và khởi tạo dữ liệu mẫu 3 bài tập (kèm trường `maxPoints`).
![EduSubmit Bước 1]![alt text](image.png)
![EduSubmit Bước 2]![alt text](image-1.png)

* **Bước 3 & Bước 4:** Kiểm tra điểm cuối `/graphql` và chặn truy vấn hỏi trường lạ (`score` -> `400 Bad Request`).
![EduSubmit Bước 3]![alt text](image-2.png)
![EduSubmit Bước 4]![alt text](image-3.png)

* **Bước 5:** Bảng điều khiển giảng viên truy vấn `id`, `title`, `dueDate`, `maxPoints`, `submissionCount` (resolver tự tính từ danh sách `Submissions`).
![EduSubmit Bước 5]![alt text](image-4.png)

* **Bước 6 & Bước 7:** Máy khách gửi 3 truy vấn trên cùng URL và đo kích thước phản hồi thực tế giữa REST và GraphQL:
  * `REST GET /api/assignments`: **625 byte** (trả về toàn bộ trường và mảng `submissions`).
  * `GraphQL POST /graphql`: **207 byte** (chỉ trả về `id`, `title`, `isOpen` -> **giảm ~67% dung lượng**).
![EduSubmit Bước 6]![alt text](image-5.png)
![EduSubmit Bước 7]![alt text](image-6.png)
### 5. Bảng kiểm thử phá thử `EduSubmit` (Bước 8 - 8 ca)
![EduSubmit Bước 8.1](image-7.png)
![EduSubmit Bước 8.2](image-8.png)
![EduSubmit Bước 8.3](image-9.png)
![EduSubmit Bước 8.4](image-10.png)
![EduSubmit Bước 8.5](image-11.png)
![EduSubmit Bước 8.6](image-12.png)
![EduSubmit Bước 8.7](image-13.png)
![EduSubmit Bước 8.8](image-14.png)
![EduSubmit Bước 8.9](image-15.png)
![EduSubmit Bước 8.10](image-16.png)
![EduSubmit Bước 8.11](image-17.png)
| STT | Ca thử (`requests.http`) | Mong đợi (Dự đoán) | Thực tế (Kết quả chạy) | Giải thích |
| :---: | :--- | :--- | :--- | :--- |
| 1 | `{ assignments { id score } }` | Lỗi `400` | `400 "Truong khong ho tro: score."` | `score` không nằm trong danh sách trường hỗ trợ |
| 2 | `{ assignments { Title } }` | Lỗi `400` | `400 "Truong khong ho tro: Title."` | GraphQL phân biệt chữ hoa và chữ thường (`title` != `Title`) |
| 3 | `{ assignments { title submissions { status } } }` | Lỗi `400` | `400 "Truy van can co dang..."` | Bộ phân tích Regex đơn giản chưa hỗ trợ truy vấn lồng `{}` |
| 4 | `{ assignment(id: 1) { title } }` | Lỗi `400` | `400 "Truy van can co dang..."` | Chưa hỗ trợ truy vấn đơn lẻ có tham số `(id: 1)` |
| 5 | `{ assignments { id id title } }` | `200 OK` | `200 OK` (`id` chỉ xuất hiện 1 lần) | Hàm `.Distinct()` tự động loại bỏ các trường bị hỏi trùng |
| 6 | `query { banana { id } assignments { id } }` | `200 OK` | `200 OK` (bỏ qua `banana`, trả về `assignments`) | Regex chỉ khớp khối `assignments { ... }` (lý do thực tế nên dùng thư viện như Hot Chocolate) |
| 7 | `POST /graphql` thiếu `Content-Type` | Lỗi `415` | `415 Unsupported Media Type` | Máy chủ từ chối body không khai báo `application/json` |
| 8 | `GET /graphql?query={assignments{id}}` | Lỗi `405` | `405 Method Not Allowed` | Endpoint chỉ chấp nhận phương thức `POST` |

---
