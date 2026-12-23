# Bài 4: Các kiểu API phía máy khách — REST và GraphQL

Môn học: **Phát triển ứng dụng phân tán** — Giảng viên: **TS. Dương Thu Mây**

---

## 1. Tổ chức thư mục theo quy định nộp bài (2 mốc giờ)

| Thư mục / Tệp | Nội dung hoàn thành | Trạng thái |
|---|---|---|
| [`BookGraphql/`](./BookGraphql/) | **Mốc trước 12h**: Đủ 8 bước máy chủ `/graphql` (cổng `5200`) + máy khách `HttpClient` chạy 3 truy vấn, bài tập **PI 4.2** (3 truy vấn A, B, C), `requests.http` (9 ca), bảng **Phá thử 6 dòng** có dự đoán trước. | Hoàn thành |
| [`EduSubmit/`](./EduSubmit/) | **Mốc trước 21h**: Đủ 8 bước `SimpleGraphqlExecutor.cs` + điểm cuối `/graphql` (cổng `5000`), trường `submissionCount` do resolver tính, trường `maxPoints` (BT1), máy khách gửi 3 truy vấn đọc `errors` đúng chuẩn, **so sánh số byte REST vs GraphQL**, **BT3** đo 10 lần gọi, `requests.http` (15 ca), bảng **Phá thử đủ 8 ca**, **BT4** lược đồ SDL. | Hoàn thành |

---

## 2. Trả lời chi tiết toàn bộ câu hỏi trong Slide Bài 4

### 2.1. Ba câu hỏi đặt vấn đề đầu giờ (Slide 3 & Slide 66)
1. **Cùng một danh sách bài tập, điện thoại cần 2 trường, trang giảng viên cần 5 trường. Một API có phục vụ được cả hai mà không thừa, không thiếu?**
   - **Trả lời**: **Được**, khi sử dụng **GraphQL**. Máy chủ công bố một lược đồ chung tại điểm cuối `/graphql`, còn mỗi máy khách tự gửi danh sách trường mình cần trong văn bản truy vấn (`{ assignments { id title } }` trên điện thoại và `{ assignments { id title dueDate submissionCount maxPoints } }` trên trang giảng viên). Máy chủ chỉ trả về đúng các khóa được chọn.
2. **Màn hình chi tiết lượt nộp cần dữ liệu từ 4 tài nguyên (`assignments`, `users`, `submissions`, `result`). Phải gọi máy chủ mấy lần?**
   - **Trả lời**: Với **REST thuần**, máy khách phải gọi **4 lần** tới 4 URI riêng biệt (nếu mỗi lượt mất `100 ms` và gọi tuần tự thì tổng thời gian chờ xấp xỉ `400 ms`). Với **GraphQL**, máy khách chỉ cần gửi **1 truy vấn lồng** duy nhất tới `POST /graphql` (mất khoảng `100 ms`), máy chủ tự ghép các quan hệ và trả về trong một phản hồi.
3. **Đã có REST rồi, khi nào mới đáng thêm GraphQL? Có nên bỏ REST không?**
   - **Trả lời**: Đáng thêm GraphQL khi ứng dụng có **nhiều màn hình hoặc nhiều loại thiết bị** (web, iOS, Android) cần các tổ hợp dữ liệu lồng nhau khác nhau, hoặc chạy trên mạng di động băng thông hạn chế. **Không nên bỏ REST**: nên giữ REST cho các thao tác ghi cốt lõi có hợp đồng cố định, tải tệp nhị phân (`multipart/form-data`), API công khai cho đối tác bên thứ ba và các tài nguyên đọc tĩnh cần tận dụng bộ nhớ đệm HTTP/CDN.

### 2.2. Các câu hỏi Kiểm tra & Thử thách trong tiết học
- **Thử thách Slide 9–10 (Chi tiết lượt nộp gọi REST mấy lần?)**: Chọn **C (4 lần)** vì trong REST thuần mỗi khối thông tin là một tài nguyên gắn với một URI riêng; gọi tuần tự 4 lần × `100 ms` ≈ `400 ms`.
- **Kiểm tra Slide 17 (`[String]!` và `[String!]` khác nhau thế nào?)**:
  - `[String]!`: Bản thân danh sách **không được `null`**, nhưng phần tử bên trong **có thể `null`** (ví dụ `["a", null]` hợp lệ, `null` bị từ chối).
  - `[String!]`: Bản thân danh sách **có thể `null`**, nhưng nếu danh sách tồn tại thì mọi phần tử bên trong **không được `null`** (ví dụ `null` hoặc `["a", "b"]` hợp lệ, `["a", null]` bị từ chối).
- **Kiểm tra Slide 19 (Bước nào trong 5 bước tương ứng với "đầu bếp nấu từng món"?)**: **Bước 4 — Thực thi (Gọi bộ phân giải / Resolver cho từng trường)**.
- **Kiểm tra Slide 21 (2 tiêu chí REST thắng & 2 tiêu chí GraphQL thắng trên EduSubmit)**:
  - **REST thắng**: (1) *Bộ nhớ đệm HTTP* (danh sách môn học/đề bài tĩnh lưu cache ngay trên trình duyệt/CDN theo URL `GET`); (2) *Đường cong học tập thấp* (nhóm phát triển dùng ngay phương thức HTTP quen thuộc, hợp đồng nộp tệp `.zip` đơn giản).
  - **GraphQL thắng**: (1) *Hình dạng dữ liệu linh hoạt* (điện thoại sinh viên chỉ lấy 3 trường tốn `189 byte` thay vì `637 byte`); (2) *Quan hệ tài nguyên lồng nhau* (bảng điều khiển giảng viên và chi tiết lượt nộp gộp nhiều tài nguyên trong 1 lượt đi–về).
- **Thử thách Slide 24–25 (Chọn REST hay GraphQL cho 4 tình huống A, B, C, D)**:
  - **A (API công khai cho đối tác tra cứu môn học)** → **REST**: Đối tác bên thứ ba cần hợp đồng đơn giản, dễ viết tài liệu Swagger, dữ liệu ít thay đổi và đệm CDN theo URL rất tốt.
  - **B (Ứng dụng di động SV 12 màn hình, mỗi màn hình ghép 3–5 tài nguyên)** → **GraphQL**: Giảm truy xuất thừa và gộp nhiều lượt gọi thành 1 lượt đi–về trên mạng di động.
  - **C (Dịch vụ nhận tệp bài nộp `.zip` 20 MB)** → **REST**: Tải tệp nhị phân (`POST multipart/form-data`) là thao tác cố định, không có nhu cầu "chọn trường".
  - **D (Bảng điều khiển giảng viên: lượt nộp, tỉ lệ chấm, SV trễ hạn)** → **GraphQL**: Màn hình tổng hợp dữ liệu từ nhiều tài nguyên có quan hệ và dễ mở rộng thêm chỉ số mới mà không sinh thêm URL.
- **Kiểm tra Slide 51 (Nêu 2 điểm khác của `EduSubmit` so với `BookGraphql`)**:
  1. Tách bộ thực thi GraphQL ra lớp riêng `SimpleGraphqlExecutor.cs` thay vì để hàm `static` trong `Program.cs`.
  2. Có trường tính toán động bởi resolver (`submissionCount = assignment.Submissions.Count`) không nằm sẵn dưới dạng thuộc tính đơn trong dữ liệu gốc, đồng thời bổ sung điểm cuối REST `GET /api/assignments` trên cổng `5000` để đo đối chiếu dung lượng byte.

### 2.3. Bảy câu hỏi ôn tập và thảo luận cuối chương 4 (Slide 67)
1. **Ví dụ over-fetching và under-fetching trong API quản lý bài tập**:
   - *Over-fetching*: Màn hình danh sách bài tập trên điện thoại sinh viên chỉ cần hiển thị `id`, `title`, `isOpen` (`189 byte`), nhưng khi gọi `GET /api/assignments` của REST thì nhận về cả `description`, `dueDate`, `maxPoints` và toàn bộ danh sách `submissions` (`637 byte`).
   - *Under-fetching*: Màn hình chi tiết một lượt nộp cần tên bài tập, họ tên sinh viên, trạng thái lượt nộp và điểm chấm; một điểm cuối `GET /api/submissions/{id}` không trả đủ mà buộc máy khách phải gọi tiếp `/api/assignments/2`, `/api/users/SV001` và `/api/submissions/{id}/result` (tổng 4 lượt gọi).
2. **Vai trò của Lược đồ (Schema), Truy vấn (Query) và Bộ phân giải (Resolver)**:
   - `Máy khách` --*(gửi Query tới POST /graphql)*--> `Kiểm tra đối chiếu Schema` --*(hợp lệ)*--> `Gọi Resolver từng trường` --*(gom Dictionary)*--> `Trả JSON { data }`.
   - **Schema**: Hợp đồng kiểu chặt quy định các kiểu, trường và điểm vào hợp lệ.
   - **Query**: Yêu cầu đọc dữ liệu do máy khách chỉ định rõ các trường muốn nhận.
   - **Resolver**: Hàm ở máy chủ chịu trách nhiệm truy xuất hoặc tính toán giá trị cho từng trường cụ thể.
3. **Giải thích `!` và `[Type!]!` trong SDL kèm ví dụ**:
   - `!` biểu thị ràng buộc **Non-Null** (cam kết trường luôn có giá trị, không bao giờ `null`), ví dụ `title: String!`.
   - `[Submission!]!` nghĩa là danh sách không được `null` **và** mọi phần tử `Submission` bên trong danh sách đó cũng không được `null` (danh sách rỗng `[]` vẫn hợp lệ).
4. **Vấn đề N+1: khi nào xảy ra và cách giải quyết**:
   - Xảy ra khi truy vấn danh sách lồng nhau (ví dụ `{ assignments { title submissions { status } } }`): máy chủ chạy **1** câu truy vấn CSDL lấy `N` bài tập, sau đó resolver của trường `submissions` lại chạy riêng **1** câu truy vấn CSDL cho từng bài tập → tổng cộng **N + 1** lần gọi CSDL.
   - Giải quyết bằng **DataLoader**: gom toàn bộ khóa ngoại `AssignmentId` trong cùng một đợt thực thi thành một câu truy vấn duy nhất `SELECT ... WHERE AssignmentId IN (1, 2, ..., N)`, rút xuống chỉ còn **2** lần gọi CSDL.
5. **Truy vấn có trường không hỗ trợ thì API trả gì? Vì sao không trả hết để máy khách tự lọc?**
   - API dừng ngay ở bước kiểm tra lược đồ (trước khi gọi resolver/CSDL) và trả về `HTTP 400` kèm thông báo trong mảng `errors` (ví dụ `"Truong khong ho tro: score."`).
   - Không trả hết để máy khách tự lọc vì: (1) làm lãng phí băng thông mạng và CPU/CSDL (quay lại hạn chế *over-fetching*); (2) nguy cơ rò rỉ dữ liệu nhạy cảm/nội bộ; (3) phá vỡ hợp đồng kiểu chặt — máy khách không phát hiện sớm lỗi gõ sai tên trường.
6. **Ứng dụng di động 12 màn hình, mỗi màn hình 3–5 tài nguyên, băng thông hạn chế: chọn gì, vì sao?**
   - Chọn **GraphQL** vì mỗi màn hình chỉ cần 1 lượt đi–về duy nhất để lấy dữ liệu từ 3–5 tài nguyên liên quan (khắc phục độ trễ mạng di động cao), chỉ truyền đúng các trường hiển thị (tiết kiệm băng thông 3G/4G và pin), đồng thời đội phát triển giao diện chủ động điều chỉnh truy vấn cho 12 màn hình mà không làm phình điểm cuối trên máy chủ.
7. **Ba chiến lược bảo vệ máy chủ GraphQL khỏi truy vấn quá sâu, quá nặng**:
   - **Giới hạn độ sâu truy vấn (Max Execution Depth)**: Từ chối các truy vấn lồng quá số cấp cho phép (ví dụ tối đa 5 cấp) để chặn truy vấn vòng lặp vô hạn.
   - **Giới hạn độ phức tạp / chi phí truy vấn (Query Complexity / Cost Analysis) & Phân trang bắt buộc**: Gán trọng số cho từng trường/danh sách, buộc dùng đối số giới hạn số lượng (`first` / `take`) và từ chối truy vấn vượt ngưỡng điểm chi phí.
   - **Giới hạn thời gian thực thi (Execution Timeout), Rate Limiting & Persisted Queries**: Ngắt truy vấn chạy quá thời gian quy định (ví dụ `5s`), giới hạn tần suất gọi theo người dùng, hoặc chỉ cho phép thực thi các truy vấn đã đăng ký trước bằng mã băm.
