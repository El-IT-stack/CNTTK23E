# Bài 1 – Tổng quan hệ thống và MEP

Họ tên: Trịnh Ngọc Tường
MSSV: DTC245200211
Lớp: CNTT-K23E

## 1. Cài đặt

- Đã cài đặt .NET 10 SDK.
- Đã cài đặt VS Code và các extension cần thiết.
- Đã cài đặt Git.
- Đã chạy thành công chương trình HelloPtudpt.

![Ket qua cai dat](anh-buoc4.png)

## 2. MepDemo (Bước 7)
Câu 1: Mỗi bài nộp sub-x chỉ được một worker xử lý. Các worker chia nhau lấy công việc từ hàng đợi để thực hiện, giúp phân phối công việc và tránh việc một bài nộp bị nhiều worker cùng xử lý.

Câu 2: Một sự kiện được gửi đến cả 3 dịch vụ đăng ký nhận sự kiện. Đây là đặc điểm của mô hình Publish–Subscribe, trong đó một sự kiện được phát ra và nhiều subscriber có thể nhận được sự kiện đó.

Câu 3:
- Request–Response: Bên gửi gửi yêu cầu và chờ bên nhận xử lý, trả về phản hồi.
- One-Way: Bên gửi gửi thông điệp cho bên nhận mà không cần chờ phản hồi nghiệp vụ.
- Queue-Based: Thông điệp được đưa vào hàng đợi, các worker lấy công việc và xử lý độc lập.
- Publish–Subscribe: Một bên phát sự kiện, nhiều dịch vụ đăng ký có thể cùng nhận sự kiện đó.
- Streaming: Dữ liệu được truyền liên tục theo luồng, bên nhận có thể xử lý từng phần thay vì chờ toàn bộ dữ liệu.

![Ket qua MepDemo 1](anh-buoc7.png)
![Ket qua MepDemo 2](anh-buoc7.2.png)
![Ket qua MepDemo 3](anh-buoc7.3.png)



## 3. BasicWebApi (Bước 8)

Kết quả kiểm thử:
- GET: 200 OK
- POST hợp lệ: 201 Created
- POST không hợp lệ: 400 Bad Request

![Ket qua BasicWebApi 1](anh-buoc8.1.png)
![Ket qua BasicWebApi 2](anh-buoc8.2.png)
![Ket qua BasicWebApi 3](anh-buoc8.3.png)

Câu 1: 
- Dòng builder.Services.AddSingleton<GreetingService>(); phải đứng trước var app = builder.Build();.
- Vì các dịch vụ cần được đăng ký vào Dependency Injection container trước khi xây dựng ứng dụng. Phương thức Build() tạo ứng dụng dựa trên các dịch vụ đã đăng ký. Nếu đăng ký sau khi ứng dụng đã được xây dựng thì không còn đúng quy trình cấu hình dịch vụ của ứng dụng.

Câu 2:
- name được lấy từ Route Parameter, tức là phần {name} trong đường dẫn URL.
- language được lấy từ Query Parameter, tức là giá trị nằm sau dấu ? trong URL.

Câu 3: 
- Vì request POST /greetings có nhiệm vụ tạo một lời chào mới. Mã trạng thái 201 Created thể hiện tài nguyên mới đã được tạo thành công. API còn trả về header Location để cung cấp địa chỉ của tài nguyên vừa tạo.
- Trong khi đó, 200 OK chỉ thông báo rằng yêu cầu đã được xử lý thành công, không nhấn mạnh việc tạo tài nguyên mới.

## 4. MiniDistributedSystem (Bước 9)

![Ket qua MiniDistributedSystem](anh-buoc9.png)

Câu 1: Gọi GET và POST:
- Lấy danh sách bài tập (GET), dùng URL: /api/assignments với mã 200 OK.
- Gửi thông tin nộp bài (POST), dùng URL: /api/submissions với mã 201 Create

Câu 2: 
- Client không tham chiếu và không dùng chung trực tiếp code với API. Hai chương trình hoạt động độc lập ở hai tiến trình khác nhau.
- Hai bên thống nhất với nhau thông qua giao thức HTTP và hợp đồng API (API Contract).

Câu 3:
- Vì việc truyền địa chỉ API thông qua tham số dòng lệnh giúp chương trình Client linh hoạt hơn. Khi API thay đổi địa chỉ hoặc cổng, người dùng chỉ cần truyền URL mới khi chạy Client mà không cần chỉnh sửa và biên dịch lại code.
- Cách làm này giúp chương trình dễ triển khai trong nhiều môi trường khác nhau như môi trường phát triển, kiểm thử và triển khai thực tế.
## 5. Thí nghiệm lỗi (Bước 10)

| # | Dự đoán | Thực tế | Đúng/Sai | Giải thích |
|---|---|---|---|---|
| A |Client không cần sửa code khi API thêm bài tập thứ 3.|Client nhận được danh sách có 3 bài tập.|Đúng|Client lấy danh sách động từ API bằng GET.|
| B |Client không thể kết nối khi API bị tắt.|Xuất hiện HttpRequestException, thường có thông báo connection refused.|Đúng|Không có máy chủ tiếp nhận request tại cổng được gọi.|
| C |Gửi StudentCode rỗng sẽ bị từ chối.|API trả 400 Bad Request. Client phát sinh ngoại lệ tại EnsureSuccessStatusCode().|Đúng|API kiểm tra dữ liệu đầu vào và từ chối dữ liệu không hợp lệ.|
| D |API chạy cổng 5050 nhưng Client gọi cổng 5000 sẽ thất bại.|Không kết nối được. Truyền URL cổng 5050 cho Client thì hoạt động.|Đúng|Địa chỉ Client gọi phải trùng với địa chỉ API đang lắng nghe.|

![Thi nghiem loi A](anh-buoc10.1.png)
![Thi nghiem loi B](anh-buoc10.2.png)
![Thi nghiem loi C va D](anh-buoc10.3.png)

## 6. Dự án EduSubmit tự làm (Bước 11-12)

- Các chức năng đã thực hiện:
+ API cung cấp thông tin trạng thái hoạt động thông qua GET /; cung cấp danh sách bài tập thông qua GET /api/assignments; tiếp nhận thông tin nộp bài thông qua POST /api/submissions; kiểm tra dữ liệu đầu vào và trả về lỗi 400 khi dữ liệu không hợp lệ; tạo mã GUID riêng cho mỗi lượt nộp bài.
+ Client lấy danh sách bài tập, gửi thông tin nộp bài và nhận kết quả từ API.

- Phần nào phải xem code mẫu: Project Submission.Api
- Kết quả kiểm thử: Chạy được và ra đầy đủ 200/201/400/404.

Luồng thông điệp:
Client --(HTTP GET /api/assignments)--> Api : request-response
Client --(HTTP POST /api/submissions)--> Api : request-response

![EduSubmit ket qua 1](anh-edusubmit-1.png)
![EduSubmit ket qua 2](anh-edusubmit-2.png)
![EduSubmit ket qua 3](anh-edusubmit-3.png)
![EduSubmit ket qua 4](anh-edusubmit-4.png)

## 7. Khó khăn gặp phải và cách giải quyết

- Khó khăn: Không tìm thấy Solution Explorer trong VS Code
- Nguyên nhân: Giao diện VS Code và C# Dev Kit không hiển thị mục Solution Explorer như hướng dẫn ban đầu.
- Cách giải quyết: Kiểm tra C# Dev Kit đã được cài đặt và bật. Sử dụng phím F5 để khởi chạy Debug trực tiếp thay vì phụ thuộc vào Solution Explorer.