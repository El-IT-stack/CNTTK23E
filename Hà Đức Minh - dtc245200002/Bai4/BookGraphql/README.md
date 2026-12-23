# BÀI THỰC HÀNH 4 – REST VÀ GRAPHQL

**Sinh viên:** Hà Đức Minh  
**Mã sinh viên:** DTC245200002  
**Lớp:** CNTTK23E  
**Môn học:** Phát triển ứng dụng phân tán

## 1. Mục tiêu

- Tìm hiểu hạn chế của REST và cơ chế truy vấn GraphQL.
- Xây dựng API GraphQL bằng ASP.NET Core.
- Thực hành truy vấn dữ liệu theo các trường được yêu cầu.
- Kiểm tra truy vấn hợp lệ và truy vấn không hợp lệ.
- So sánh REST và GraphQL trong hệ thống EduSubmit.

## 2. Công nghệ sử dụng

- C# và .NET 10.
- ASP.NET Core Minimal API.
- HTTP POST.
- JSON.
- HttpClient.
- Visual Studio Code và REST Client.

## 3. Cấu trúc dự án

```text
BookGraphql/
├── src/
│   ├── BookGraphql.Api/
│   │   └── Program.cs
│   └── BookGraphql.Client/
│       └── Program.cs
├── requests.http
├── README.md
└── BookGraphql.sln
```

## 4. Kết quả thực hiện BookGraphql

API chạy tại địa chỉ:

`http://localhost:5200`

Endpoint GraphQL:

`POST http://localhost:5200/graphql`

Dữ liệu sách gồm các trường:

- id
- title
- author
- year
- genre
- maxPoints

### 4.1. Truy vấn rút gọn

```graphql
query {
    books {
        id
        title
    }
}
```

Kết quả: API chỉ trả về hai trường `id` và `title` theo yêu cầu.

### 4.2. Truy vấn đầy đủ

```graphql
query {
    books {
        id
        title
        author
        year
        genre
        maxPoints
    }
}
```

Kết quả: API trả về các trường được yêu cầu, bao gồm `maxPoints`.

### 4.3. Kiểm tra trường không hỗ trợ

```graphql
query {
    books {
        id
        title
        price
    }
}
```

Kết quả mong đợi: HTTP 400 và thông báo trường `price` không được hỗ trợ.

## 5. Năm câu hỏi thiết kế cho EduSubmit

### Câu 1. Cần hiển thị những trường dữ liệu nào?

- Danh sách sinh viên: `id`, `title`, `isOpen`.
- Bảng điều khiển giảng viên: `id`, `title`, `dueDate`, `submissionCount`.

### Câu 2. Các kiểu dữ liệu và quan hệ là gì?

Đối tượng Assignment gồm:

- `id`
- `title`
- `description`
- `dueDate`
- `isOpen`
- `submissionCount`

Một Assignment có thể có nhiều Submission.

### Câu 3. Điểm vào của GraphQL là gì?

Sử dụng trường truy vấn gốc `Query.assignments`.

Client gửi truy vấn bằng HTTP POST tới `/graphql`.

### Câu 4. Resolver xử lý dữ liệu như thế nào?

- Các trường thông thường đọc dữ liệu từ thuộc tính của Assignment.
- `dueDate` được định dạng theo `yyyy-MM-dd`.
- `submissionCount` được tính bằng số lượng Submission thuộc Assignment.

### Câu 5. Hệ thống xử lý lỗi như thế nào?

- Truy vấn rỗng: trả HTTP 400 và thông tin lỗi.
- Truy vấn sai định dạng: trả HTTP 400 và thông tin lỗi.
- Trường không được hỗ trợ: trả HTTP 400 và thông tin lỗi.
- Truy vấn hợp lệ: trả HTTP 200 và dữ liệu trong `data`.

## 6. Giải thích kỹ thuật

### 6.1. Vì sao sử dụng Dictionary?

`Dictionary<string, object?>` cho phép tạo đối tượng JSON linh hoạt theo những trường mà Client yêu cầu.

Ví dụ, nếu Client chỉ yêu cầu `id` và `title`, API chỉ tạo hai cặp khóa – giá trị tương ứng thay vì trả về toàn bộ thuộc tính của Book.

Cách làm này phù hợp với mục tiêu thực hành GraphQL: Client chủ động lựa chọn dữ liệu cần nhận.

### 6.2. Vì sao Client sử dụng JsonElement?

`JsonElement` cho phép đọc dữ liệu JSON có cấu trúc linh hoạt mà không cần tạo trước một lớp C# cố định cho mọi hình dạng phản hồi.

Điều này phù hợp khi GraphQL có thể trả về những tập trường khác nhau tùy truy vấn.

### 6.3. Nên sử dụng REST hay GraphQL cho EduSubmit?

REST phù hợp với các thao tác nghiệp vụ rõ ràng như liệt kê bài tập, xem chi tiết và gửi bài nộp. REST có cấu trúc endpoint dễ hiểu, dễ kiểm thử và phù hợp với các chức năng CRUD.

GraphQL phù hợp khi nhiều màn hình cần các tập trường khác nhau từ cùng một dữ liệu. Client có thể chỉ yêu cầu các trường cần thiết, hạn chế dữ liệu dư thừa.

Đối với EduSubmit, có thể sử dụng REST cho các thao tác nghiệp vụ và GraphQL cho các màn hình tổng hợp dữ liệu linh hoạt. Nếu hệ thống nhỏ và các yêu cầu dữ liệu đơn giản, REST là lựa chọn dễ triển khai và bảo trì hơn.

## 7. Bảng thực nghiệm và phá thử

| STT | Thao tác | Dự đoán | Kết quả thực tế | Giải thích |
|---|---|---|---|---|
| 1 | Truy vấn `id`, `title` | HTTP 200, chỉ trả hai trường | Điền sau khi kiểm thử | Client chỉ nhận trường đã yêu cầu |
| 2 | Truy vấn trường `price` | HTTP 400 | Điền sau khi kiểm thử | `price` không thuộc danh sách trường hỗ trợ |
| 3 | Gửi truy vấn rỗng | HTTP 400 | Điền sau khi kiểm thử | Query không có nội dung |
| 4 | Truy vấn `Title` sai chữ hoa | HTTP 400 | Điền sau khi kiểm thử | Tên trường được kiểm tra phân biệt chữ hoa và chữ thường |
| 5 | Thiếu Content-Type | HTTP 415 | Điền sau khi kiểm thử | Request không khai báo kiểu nội dung JSON |

**Lưu ý:** Cần cập nhật cột kết quả thực tế theo kết quả chạy trên máy, không ghi kết quả dự đoán thay cho kết quả đã kiểm chứng.

## 8. Kết luận

Qua bài thực