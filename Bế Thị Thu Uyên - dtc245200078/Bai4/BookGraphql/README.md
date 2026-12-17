# Bài thực hành 4 — GraphQL căn bản với .NET 10 (BookGraphql)

## Thông tin sinh viên
- **Họ và tên:** Bế Thị Thu Uyên
- **Mã sinh viên:** DTC245200078
- **Lớp:** CNTT K23E

---

## 1. Giới thiệu & Kiến trúc hệ thống

Dự án triển khai một dịch vụ **GraphQL tối giản** tự xây dựng hoàn toàn bằng .NET 10 (không sử dụng thư viện ngoài) nhằm làm rõ cơ chế hoạt động cốt lõi của GraphQL qua một điểm cuối duy nhất `POST /graphql`:

- **`src/BookGraphql.Api`**: Máy chủ Web API lưu trữ dữ liệu sách mẫu trong bộ nhớ, tiếp nhận văn bản truy vấn GraphQL, kiểm tra qua 4 nấc xác thực (`ExecuteQuery`), định hình dữ liệu trả về đúng theo các trường máy khách yêu cầu (`ShapeBook`) và đảm bảo phản hồi JSON chuẩn chỉ gồm hai khóa `data` và `errors` (sử dụng `[JsonIgnore]` ẩn thuộc tính nội bộ `HasErrors`).
- **`src/BookGraphql.Client`**: Ứng dụng Console đóng vai trò máy khách sử dụng `HttpClient` gửi đồng thời 3 truy vấn khác nhau tới máy chủ, kiểm tra mã trạng thái HTTP trước khi đọc dữ liệu động bằng `JsonElement`.
- **`requests.http`**: Bộ 5 ca kiểm thử HTTP chuẩn hóa để kiểm tra trực tiếp các kịch bản thành công (`200 OK`) và từ chối lỗi (`400 Bad Request`).

### Cấu trúc thư mục
```text
BookGraphql/
├── src/
│   ├── BookGraphql.Api/
│   │   ├── Program.cs
│   │   └── BookGraphql.Api.csproj
│   └── BookGraphql.Client/
│       ├── Program.cs
│       └── BookGraphql.Client.csproj
├── BookGraphql.slnx
├── requests.http
├── ket-qua-chay.png
└── README.md
## 3. Kết quả chạy thực tế
b1:
![alt text](image.png)
b2:
![alt text](image-1.png)
b3:
![alt text](image-3.png)
b4:
![alt text](image-4.png)
b5:
![alt text](image-5.png)
![alt text](image-6.png)
![alt text](image-7.png)
![alt text](image-8.png)
b6:
![alt text](image-9.png)
b7:
7.1
![alt text](image-10.png)
7.2
![alt text](image-11.png)
7.3
![alt text](image-12.png)
7.4
![alt text](image-13.png)
7.5
![alt text](image-14.png)
b8:
![alt text](image-15.png)
## 4. Bảng Phá thử BookGraphql (Dự đoán trước — Chạy sau)

| Thao tác | Dự đoán của em | Kết quả thật (đã chạy) | Giải thích |
| :--- | :--- | :--- | :--- |
| `Truy vấn { books { Title } }` | Máy chủ trả về lỗi `400 Bad Request` vì chữ `T` viết hoa trong `Title` không khớp với tên trường chữ thường trong lược đồ. | `400 "Truong khong ho tro: Title"` | Tên trường trong GraphQL và bộ kiểm tra phân biệt chữ hoa – thường (`StringComparer.Ordinal`). |
| `{ book(id: 3) { title } }` | Máy chủ trả về lỗi `400 Bad Request` vì biểu thức chính quy chỉ khớp mẫu `books { ... }`, chưa hỗ trợ tham số lọc. | `400 "Truy van can co dang..."` | Phiên bản tối giản chưa cài đặt bộ phân tích `argument`. |
| `Thân { "query": "" }` | Máy chủ chặn ngay ở bước kiểm tra đầu tiên và trả về lỗi `400 Bad Request` do chuỗi truy vấn rỗng. | `400 "khong duoc rong"` | Nấc 1 của `ExecuteQuery` (`string.IsNullOrWhiteSpace`). |
| `GET /graphql` | Máy chủ trả về mã lỗi HTTP `405` vì điểm cuối `/graphql` chỉ được ánh xạ cho phương thức `POST`. | `405 Method Not Allowed` | Điểm cuối chỉ cấu hình `app.MapPost("/graphql", ...)`. |
| `Bỏ header Content-Type` | Máy chủ từ chối xử lý với mã lỗi `415` do không nhận diện được định dạng dữ liệu JSON gửi lên. | `415 Unsupported Media Type` | Cơ chế Model Binding của ASP.NET Core yêu cầu `Content-Type: application/json`. |
| `Tắt máy chủ rồi chạy máy khách` | Chương trình máy khách văng ngoại lệ kết nối mạng và dừng lại vì không có tiến trình nào lắng nghe tại cổng `5200`. | `HttpRequestException: Connection refused` | Máy chủ và máy khách là hai tiến trình hệ điều hành độc lập. |
## Phần 3: Trả lời 3 câu hỏi đầu giờ

1. **Cùng một danh sách bài tập, điện thoại cần 2 trường, trang giảng viên cần 5 trường. Một API có phục vụ được cả hai mà không thừa, không thiếu?**
   * **Trả lời:** Được, nếu máy khách tự mô tả trường cần lấy trong truy vấn GraphQL. Đã thấy thực tế trên cùng điểm cuối `POST /graphql`, hai truy vấn trả về hai hình dạng JSON khác nhau: truy vấn gọn cho sinh viên trả về 3 trường (`id`, `title`, `isOpen` - 207 byte) và truy vấn bảng điều khiển giảng viên trả về 5 trường (`id`, `title`, `dueDate`, `maxPoints`, `submissionCount`).
2. **Màn hình chi tiết lượt nộp cần dữ liệu từ 4 tài nguyên. Phải gọi máy chủ mấy lần?**
   * **Trả lời:** Với **REST** thuần túy phải gọi **4 lượt đi–về** (mỗi khối là một tài nguyên riêng). Với **GraphQL** chỉ cần gọi **1 truy vấn lồng** duy nhất để máy chủ tự ghép dữ liệu.
3. **Đã có REST rồi, khi nào mới đáng thêm GraphQL? Có nên bỏ REST không?**
   * **Trả lời:** Chỉ đáng thêm GraphQL khi nhiều màn hình cần tổ hợp dữ liệu khác nhau hoặc chạy trên mạng di động băng thông hạn chế. **Không bỏ REST**, mà giữ lại REST cho các thao tác CRUD cốt lõi, tải tệp tin và các điểm cuối cần bộ nhớ đệm HTTP.