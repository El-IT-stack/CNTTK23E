# Báo cáo thực hành Bài 4: Xây dựng API GraphQL với .NET

## Phần 1: Thực hành `BookGraphql` (8 bước)

### 1. Lệnh biên dịch và chạy thực tế
```powershell
# Biên dịch toàn bộ solution
cd BookGraphql
dotnet build

# Terminal 1: Chạy máy chủ GraphQL API (cổng 5200)
dotnet run --project src/BookGraphql.Api --urls http://localhost:5200

# Terminal 2: Chạy máy khách gửi 3 truy vấn kiểm thử
dotnet run --project src/BookGraphql.Client -- http://localhost:5200
```

### 2. Kết quả thực hiện từng bước
* **Bước 1:** Tạo solution và biên dịch dự án (`Build succeeded, 0 Error(s)`)
![Bước 1 - Build thành công](images/Buoc1-build-thanh-cong.png)

* **Bước 2:** Khởi tạo dữ liệu mẫu 5 cuốn sách
![Bước 2 - Dữ liệu mẫu](images/B2-du-lieu-mau.png)

* **Bước 3:** Kiểm tra endpoint `/graphql`
![Bước 3 - Endpoint GraphQL](images/B3-endpoint-graphql.png)

* **Bước 4:** Hàm tách trường truy vấn (`ParseBookFields`)
![Bước 4 - ParseBookFields](images/B4-parse-fields.png)

* **Bước 5:** Kiểm tra lỗi `400 Bad Request` khi hỏi trường lạ (`price`)
![Bước 5 - Lỗi 400](images/B5-execute-query-loi-400.png)

* **Bước 6:** Kiểm tra bộ phân giải trả đúng trường được chọn
![Bước 6 - ShapeBook Resolver](images/B6-shapebook-resolver.png)

* **Bước 7:** Máy khách chạy 3 truy vấn trên cùng một endpoint
![Bước 7 - Phần 1](images/B7-client-phan1.png)
![Bước 7 - Phần 2](images/B7-client-phan2.png)

### 3. Bảng kiểm thử phá thử `BookGraphql` (Bước 8 - 4 ca)
![Bước 8 - Phá thử 405](images/B8-pha-thu.png)

| STT | Ca thử (Thao tác) | Mong đợi (Dự đoán) | Thực tế (Kết quả chạy) | Giải thích |
| :---: | :--- | :--- | :--- | :--- |
| 1 | Gửi trường không tồn tại (`price`) | Lỗi `400 Bad Request` | `400` - `"Truong khong ho tro: price"` | Kiểm tra danh sách trường hợp lệ trước khi phân giải |
| 2 | Gửi truy vấn rỗng (`"query": ""`) | Lỗi `400 Bad Request` | `400` - `"Truy van GraphQL khong duoc rong."` | Chặn chuỗi rỗng ở nấc kiểm tra đầu tiên |
| 3 | Gọi nhầm phương thức `GET /graphql` | Lỗi `405 Method Not Allowed` | `405 Method Not Allowed` (`Allow: POST`) | Endpoint chỉ ánh xạ `MapPost("/graphql")` |
| 4 | Gửi `POST /graphql` thiếu `Content-Type` | Lỗi `415 Unsupported Media Type` | `415 Unsupported Media Type` | ASP.NET Core yêu cầu header `application/json` |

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
![EduSubmit Bước 1](images/Edu-B1-tao-solution.png)
![EduSubmit Bước 2](images/Edu-B2-du-lieu-mau.png)

* **Bước 3 & Bước 4:** Kiểm tra điểm cuối `/graphql` và chặn truy vấn hỏi trường lạ (`score` -> `400 Bad Request`).
![EduSubmit Bước 3](images/Edu-B3-endpoint-graphql.png)
![EduSubmit Bước 4](images/Edu-B4-kiem-tra-loi-400.png)

* **Bước 5:** Bảng điều khiển giảng viên truy vấn `id`, `title`, `dueDate`, `maxPoints`, `submissionCount` (resolver tự tính từ danh sách `Submissions`).
![EduSubmit Bước 5](images/Edu-B5-dashboard-gv.png)

* **Bước 6 & Bước 7:** Máy khách gửi 3 truy vấn trên cùng URL và đo kích thước phản hồi thực tế giữa REST và GraphQL:
  * `REST GET /api/assignments`: **625 byte** (trả về toàn bộ trường và mảng `submissions`).
  * `GraphQL POST /graphql`: **207 byte** (chỉ trả về `id`, `title`, `isOpen` -> **giảm ~67% dung lượng**).
![EduSubmit Bước 6](images/Edu-B6-client-code.png)
![EduSubmit Bước 7](images/Edu-B7-client-do-byte.png)

### 5. Bảng kiểm thử phá thử `EduSubmit` (Bước 8 - 8 ca)
![EduSubmit Bước 8](images/Edu-B8-pha-thu.png)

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

## Phần 3: Trả lời 3 câu hỏi đầu giờ

1. **Cùng một danh sách bài tập, điện thoại cần 2 trường, trang giảng viên cần 5 trường. Một API có phục vụ được cả hai mà không thừa, không thiếu?**
   * **Trả lời:** Được, nếu máy khách tự mô tả trường cần lấy trong truy vấn GraphQL. Đã thấy thực tế trên cùng điểm cuối `POST /graphql`, hai truy vấn trả về hai hình dạng JSON khác nhau: truy vấn gọn cho sinh viên trả về 3 trường (`id`, `title`, `isOpen` - 207 byte) và truy vấn bảng điều khiển giảng viên trả về 5 trường (`id`, `title`, `dueDate`, `maxPoints`, `submissionCount`).
2. **Màn hình chi tiết lượt nộp cần dữ liệu từ 4 tài nguyên. Phải gọi máy chủ mấy lần?**
   * **Trả lời:** Với **REST** thuần túy phải gọi **4 lượt đi–về** (mỗi khối là một tài nguyên riêng). Với **GraphQL** chỉ cần gọi **1 truy vấn lồng** duy nhất để máy chủ tự ghép dữ liệu.
3. **Đã có REST rồi, khi nào mới đáng thêm GraphQL? Có nên bỏ REST không?**
   * **Trả lời:** Chỉ đáng thêm GraphQL khi nhiều màn hình cần tổ hợp dữ liệu khác nhau hoặc chạy trên mạng di động băng thông hạn chế. **Không bỏ REST**, mà giữ lại REST cho các thao tác CRUD cốt lõi, tải tệp tin và các điểm cuối cần bộ nhớ đệm HTTP.