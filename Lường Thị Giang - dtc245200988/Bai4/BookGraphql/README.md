# BookGraphql — Bài 4: GraphQL Server & HttpClient

- **Sinh viên:** Lường Thị Giang
- **Mã sinh viên:** DTC245200988
- **Lớp:** CNTTK23E

## 1. Tổng quan & Kiến trúc

Dự án gồm hai tiến trình độc lập giao tiếp qua điểm cuối duy nhất `POST /graphql`:

- **Máy chủ (`src/BookGraphql.Api`)**: Lắng nghe tại `http://localhost:5200`, kiểm tra truy vấn 4 nấc, lọc trường theo yêu cầu (`ShapeBook`), và trả về cấu trúc `GraphqlResponse` gồm `data` hoặc `errors` (đặt `[JsonIgnore]` cho `HasErrors` để JSON chuẩn hơn).
- **Máy khách (`src/BookGraphql.Client`)**: Gửi truy vấn bằng `HttpClient.PostAsJsonAsync("/graphql", ...)`, kiểm tra mã trạng thái và `errors` trước khi đọc `data` bằng `JsonElement` theo từng truy vấn.
- **Tệp kiểm thử (`requests.http`)**: Chứa các kịch bản kiểm thử các ca truy vấn hợp lệ, lỗi trường, truy vấn rỗng, sai phân biệt hoa/thường và sai phương thức HTTP.

## 2. Các bước thực hiện (B1 – B8)

### B1. Khởi tạo cấu trúc dự án `BookGraphql`

![Bước 1]![alt text](image.png)

### B2. Xây dựng mô hình dữ liệu & `GraphqlResponse`

![Bước 2]![alt text](image-1.png)

### B3. Cài đặt điểm cuối `POST /graphql` và kiểm tra truy vấn trên Server

![Bước 3]![alt text](image-2.png)

### B4. Xây dựng `BookGraphql.Client` gửi truy vấn và đọc `JsonElement`

![Bước 4]![alt text](image-3.png)

### B5. Khởi chạy máy chủ (`src/BookGraphql.Api`)

![Bước 5]![alt text](image-4.png)

### B6. Chạy máy khách (`src/BookGraphql.Client`) với các truy vấn

![Bước 6]![alt text](image-5.png)

### B7. Kiểm thử trường hợp lỗi & các ca phá thử

![Bước 7]![alt text](image-7.png)
7.2 ![alt text](image-8.png)
7.3 ![alt text](image-9.png)
7.4 ![alt text](image-10.png)
7.5 ![alt text](image-11.png)

### B8. Hoàn thiện tài liệu `README.md`, commit & đẩy code

![Bước 8] ![alt text](image-12.png)

## 3. Cách chạy hai tiến trình

- **Terminal 1 (Máy chủ)**:
  ```powershell
  dotnet run --project src/BookGraphql.Api --urls http://localhost:5200
  ```

---

## Phần 3: Trả lời 3 câu hỏi đầu giờ

1. **Cùng một danh sách bài tập, điện thoại cần 2 trường, trang giảng viên cần 5 trường. Một API có phục vụ được cả hai mà không thừa, không thiếu?**
   - **Trả lời:** Được, nếu máy khách tự mô tả các trường cần lấy trong câu truy vấn GraphQL. Thực tế trên cùng điểm cuối POST /graphql, hai truy vấn trả về hai cấu trúc JSON khác nhau: truy vấn gọn cho sinh viên chỉ lấy các trường cần thiết (id, 	itle, isOpen), còn truy vấn bảng điều khiển giảng viên lấy đầy đủ 5 trường (id, 	itle, dueDate, maxPoints, submissionCount) mà không gây thừa hay thiếu dữ liệu.

2. **Màn hình chi tiết lượt nộp cần dữ liệu từ 4 tài nguyên. Phải gọi máy chủ mấy lần?**
   - **Trả lời:** Với **REST** thuần túy phải gọi **4 lượt request/response** (mỗi tài nguyên tương ứng một endpoint riêng). Với **GraphQL** chỉ cần gọi **1 truy vấn lồng (nested query)** duy nhất để máy chủ tự tổng hợp dữ liệu từ 4 tài nguyên và trả về trong một lần.

3. **Đã có REST rồi, khi nào mới đáng thêm GraphQL? Có nên bỏ REST không?**
   - **Trả lời:** Chỉ đáng bổ sung GraphQL khi ứng dụng có nhiều loại màn hình (Web, Mobile) cần tổ hợp dữ liệu khác nhau hoặc chạy trên mạng di động băng thông hạn chế cần tối ưu dung lượng tải. **Không nên bỏ REST**, mà giữ lại REST cho các thao tác CRUD cốt lõi, tải/upload tệp tin và các endpoint cần tận dụng bộ nhớ đệm HTTP (HTTP Caching).
