# Bài 4 – REST và GraphQL

**Sinh viên:** Nguyễn Duy Trường  
**MSSV:** dtc245200120  
**Môn học:** Phát triển ứng dụng phân tán

## 1. Mục tiêu

- Xây dựng API GraphQL tối giản bằng ASP.NET Core Minimal API.
- Cho phép máy khách lựa chọn trường dữ liệu cần lấy.
- Kiểm tra truy vấn, xử lý phản hồi `data` và `errors`.
- So sánh kích thước thân phản hồi REST và GraphQL.

## 2. Cấu trúc và công nghệ

- `BookGraphql/`: API và Console Client quản lý sách, cổng 5200.
- `GraphqlSubmissionSystem/`: API và Console Client quản lý bài tập, cổng 5000.
- `screenshots/`: ảnh minh chứng các bước thực hành.
- Công nghệ: .NET 10, C#, ASP.NET Core Minimal API, HttpClient, Regex, System.Text.Json, REST Client.
- Dữ liệu lưu trong bộ nhớ; không sử dụng thư viện GraphQL bên ngoài.

## 3. Solution 1 – BookGraphql

### Hướng dẫn chạy

Từ thư mục Bai4, mở hai terminal. Terminal 1:

```powershell
cd BookGraphql
dotnet build
dotnet run --project src/BookGraphql.Api --urls http://localhost:5200
```

Terminal 2 (cũng từ Bai4):

```powershell
cd BookGraphql
dotnet run --project src/BookGraphql.Client -- http://localhost:5200
```

### Kết quả thực hành

#### B1. Tạo solution và hai project

![B1 BookGraphql](screenshots/B1Book.png)

#### B2. Record Book và dữ liệu 5 cuốn sách

![B2 BookGraphql](screenshots/B2Book.png)

#### B3. Endpoint POST /graphql

![B3 BookGraphql](screenshots/B3Book.png)

#### B4. ParseBookFields – phân tích trường bằng Regex

![B4 BookGraphql](screenshots/B4Book.png)

#### B5. ExecuteQuery – kiểm tra truy vấn

![B5 BookGraphql](screenshots/B5Book.png)

#### B6. ShapeBook – lựa chọn trường

![B6 BookGraphql](screenshots/B6Book.png)

#### B7. Console Client – ba truy vấn

![B7 BookGraphql](screenshots/B7Book.png)

#### B8. Kiểm thử và phá thử

File `BookGraphql/requests.http` có 9 ca kiểm thử.

| Thao tác | Dự đoán | Kết quả ghi nhận | Giải thích |
|---|---|---|---|
| Trường price | 400 | 400 | Không thuộc danh sách trường hỗ trợ |
| Truy vấn rỗng | 400 | 400 | Kiểm tra chuỗi rỗng |
| Truy vấn books sai dạng (students) | 400 | 400 | Không khớp mẫu books |
| Thiếu Content-Type | 415 | 415 | Model binding yêu cầu JSON |
| Trường Title | 400 | Chưa xác nhận từ ảnh | Phân biệt hoa thường |
| GET /graphql | 405 | Chưa xác nhận từ ảnh | Chỉ ánh xạ POST |

**GET /**

![GET /](screenshots/B8Book_1.png)

**Truy vấn rút gọn**

![Truy vấn rút gọn](screenshots/B8Book_2.png)

**Truy vấn đầy đủ**

![Truy vấn đầy đủ](screenshots/B8Book_3.png)

**Trường price**

![Trường price](screenshots/B8BooK_4.png)

**Truy vấn rỗng**

![Truy vấn rỗng](screenshots/B8Book_5.png)

**Thiếu Content-Type**

![Thiếu Content-Type](screenshots/B8Book_6.png)

## 4. Solution 2 – GraphqlSubmissionSystem (EduSubmit)

### Thiết kế – năm câu hỏi

1. **Màn hình cần trường nào?** Sinh viên cần `id`, `title`, `isOpen`; giảng viên cần `id`, `title`, `dueDate`, `submissionCount`.
2. **Kiểu và quan hệ?** Assignment có các trường id, title, description, dueDate, isOpen, maxPoints và danh sách Submission. Một bài tập có nhiều lượt nộp. Submission gồm studentCode và status.
3. **Điểm vào?** `POST /graphql` với truy vấn `assignments`; REST sử dụng `GET /api/assignments`.
4. **Resolver lấy dữ liệu từ đâu?** Từ danh sách Assignment trong bộ nhớ; dueDate được định dạng yyyy-MM-dd; submissionCount được tính bằng Submissions.Count; maxPoints lấy từ thuộc tính MaxPoints.
5. **Lỗi và giới hạn?** Truy vấn rỗng, sai mẫu hoặc trường lạ trả HTTP 400 và errors; truy vấn hợp lệ trả HTTP 200 và data. Bộ phân tích Regex chưa hỗ trợ đầy đủ truy vấn lồng, argument hoặc nhiều trường gốc.

### Hướng dẫn chạy

Terminal 1 (từ Bai4):

```powershell
cd GraphqlSubmissionSystem
dotnet build
dotnet run --project src/Submission.GraphqlApi --urls http://localhost:5000
```

Terminal 2 (từ Bai4):

```powershell
cd GraphqlSubmissionSystem
dotnet run --project src/Submission.GraphqlClient -- http://localhost:5000
```

### Kết quả thực hành

#### B1. Tạo solution và hai project

![B1 EduSubmit](screenshots/B1Graph.png)

#### B2. Record Assignment, Submission và ba bài tập mẫu

![B2 EduSubmit](screenshots/B8B2Graph.png)

#### B3. Endpoint REST, GraphQL và executor

![B3 EduSubmit](screenshots/B8B3Graph.png)

#### B4. Execute – kiểm tra truy vấn

![B4 EduSubmit](screenshots/B8B4Graph.png)

#### B5. ShapeAssignment và submissionCount

![B5 EduSubmit](screenshots/B8B5Graph.png)

#### B6. Console Client – ba truy vấn

![B6 EduSubmit](screenshots/B8B6Graph.png)

#### B7. So sánh kích thước phản hồi

![B7 EduSubmit](screenshots/B8B7Graph.png)

Kết quả đo tại B7 (trước khi thêm maxPoints):

| Chỉ số | Kết quả |
|---|---:|
| REST | 583 byte |
| GraphQL | 189 byte |
| Tiết kiệm | 394 byte |
| Tỷ lệ giảm | 67,58% |

Tỷ lệ giảm = (583 - 189) / 583 × 100%. Đây là kích thước thân phản hồi, không bao gồm HTTP headers. Sau khi thêm maxPoints, kích thước REST có thể thay đổi.

#### B8. Kiểm thử và bài tập BT1

File `GraphqlSubmissionSystem/requests.http` có 15 ca kiểm thử. Mở file bằng REST Client trong VS Code, bật API tương ứng và chọn Send Request.

BT1 bổ sung maxPoints vào record Assignment, dữ liệu mẫu, SupportedAssignmentFields và ShapeAssignment.

```graphql
query { assignments { id title maxPoints } }
```

Dữ liệu mẫu: 10, 20, 30 điểm.

![Kiểm thử maxPoints](screenshots/B8B8Graph_1.png)

### Bảng phá thử EduSubmit

| Thao tác | Dự đoán | Kết quả ghi nhận | Giải thích |
|---|---|---|---|
| Truy vấn lồng | 400 | 400 | Regex chưa hỗ trợ lựa chọn lồng |
| Argument id | 400 | 400 | Chưa hỗ trợ argument |
| Lặp trường id | 200 | 200, id xuất hiện một lần | Distinct loại trường trùng |
| Thiếu Content-Type | 415 | 415 | Model binding yêu cầu JSON |
| GET /graphql | 405 | 405 | Chỉ ánh xạ POST |
| Sai khóa q | 400 | 400 | Query nhận null |
| Trường Title | 400 | Chưa xác nhận từ ảnh | Phân biệt hoa thường |
| Truy vấn banana kèm assignments | 200 | Chưa xác nhận từ ảnh | Regex chỉ tìm assignments |

**Kiểm thử thiếu Content-Type**

![Kiểm thử thiếu Content-Type](screenshots/B8Graph_2.png)

**Truy vấn sai dạng**

![Truy vấn sai dạng](screenshots/B8Graph_3.png)

**Truy vấn sai dạng**

![Truy vấn sai dạng](screenshots/B8Graph_4.png)

**Kiểm thử lựa chọn trường**

![Kiểm thử lựa chọn trường](screenshots/B8Graph_5..png)

**Phản hồi 415**

![Phản hồi 415](screenshots/B8Graph_6.png)

**GET /graphql**

![GET /graphql](screenshots/B8Graph_7.png)

**Sai khóa q**

![Sai khóa q](screenshots/B8Graph_8.png)

## 5. Giải thích kỹ thuật

**Dictionary:** API dùng Dictionary<string, object?> để xây dựng JSON động, chỉ có các khóa được hỏi trong truy vấn. Không cần tạo DTO riêng cho mỗi màn hình.

**JsonElement:** Client đọc data bằng JsonElement vì hình dạng JSON phụ thuộc vào truy vấn và có thể thay đổi.

**REST và GraphQL:** REST phù hợp các thao tác nghiệp vụ cố định như tạo bài tập, nộp bài và đọc trạng thái. GraphQL phù hợp các màn hình cần những tổ hợp trường khác nhau như danh sách sinh viên và bảng điều khiển giảng viên. Hai kiểu API có thể cùng tồn tại.

## 6. Kết luận

Hai solution minh họa cơ chế yêu cầu–phản hồi qua HTTP, lựa chọn trường và xử lý lỗi GraphQL. Kết quả đo tại B7 cho thấy truy vấn rút gọn giảm kích thước thân phản hồi. Bộ thực thi Regex chỉ phục vụ học tập, chưa phải một bộ thực thi GraphQL đầy đủ.
