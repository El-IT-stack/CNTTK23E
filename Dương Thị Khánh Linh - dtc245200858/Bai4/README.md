# Bài 4 — Các kiểu API phía máy khách: REST và GraphQL

**Sinh viên:** Dương Thị Khánh Linh — **MSSV:** dtc245200858  
**Nền tảng:** .NET 10, ASP.NET Core Minimal API, không dùng thư viện GraphQL bên ngoài.

## 1. Cấu trúc và cách chạy

```text
Bai4/
├── .gitignore
├── BookGraphql/
│   ├── BookGraphql.slnx
│   ├── requests.http
│   └── src/
│       ├── BookGraphql.Api/
│       └── BookGraphql.Client/
└── GraphqlSubmissionSystem/
    ├── GraphqlSubmissionSystem.slnx
    ├── requests.http
    └── src/
        ├── Submission.GraphqlApi/
        └── Submission.GraphqlClient/
```

`.gitignore` trong `Bai4` loại trừ mọi thư mục `bin/` và `obj/`. Mở hai terminal riêng cho từng API:

```powershell
# Terminal 1 — BookGraphql API
cd .\Bai4\BookGraphql
$env:ASPNETCORE_URLS = "http://localhost:5200"
dotnet run --no-launch-profile --project .\src\BookGraphql.Api\BookGraphql.Api.csproj
```

```powershell
# Terminal 2 — EduSubmit API
cd .\Bai4\GraphqlSubmissionSystem
$env:ASPNETCORE_URLS = "http://localhost:5000"
dotnet run --no-launch-profile --project .\src\Submission.GraphqlApi\Submission.GraphqlApi.csproj
```

Chạy client tương ứng ở terminal khác:

```powershell
dotnet run --project .\Bai4\BookGraphql\src\BookGraphql.Client\BookGraphql.Client.csproj
dotnet run --project .\Bai4\GraphqlSubmissionSystem\src\Submission.GraphqlClient\Submission.GraphqlClient.csproj
```

Chạy request thủ công trong `BookGraphql/requests.http` và `GraphqlSubmissionSystem/requests.http` khi API tương ứng đang hoạt động.

## 2. BookGraphql

API chạy tại `http://localhost:5200`. `GET /` trả thông tin dịch vụ; `POST /graphql` nhận JSON có thuộc tính `query`. Dữ liệu gồm năm sách trong bộ nhớ. `BookGraphqlExecutor` dùng Regex để nhận diện đúng dạng truy vấn `{ books { ... } }`, kiểm tra trường và chỉ trả các trường đã yêu cầu.

Executor phân biệt truy vấn rỗng, sai cú pháp và trường không được hỗ trợ; các trường hợp lỗi trả HTTP 400 cùng thuộc tính `errors`. Yêu cầu thiếu Content-Type JSON trả HTTP 415. Client dùng `HttpClient` và `JsonDocument` để chạy truy vấn rút gọn, truy vấn đầy đủ và truy vấn lỗi; client kiểm tra `errors` và HTTP status trước khi đọc `data`, đồng thời thông báo lỗi mạng/JSON thay vì kết thúc bất thường.

## 3. EduSubmit GraphQL

API chạy tại `http://localhost:5000`. Dữ liệu mẫu có ba bài tập; mỗi `Assignment` gồm `Id`, `Title`, `Description`, `DueDate` (`DateOnly`), `IsOpen`, `Submissions` và `MaxPoints`. `GET /api/assignments` trả danh sách REST đầy đủ để làm mốc so sánh. `POST /graphql` dùng một instance `SimpleGraphqlExecutor`.

Executor chỉ nhận các trường `id`, `title`, `description`, `dueDate`, `isOpen`, `maxPoints` và `submissionCount`. `dueDate` được định dạng `yyyy-MM-dd`; `submissionCount` được tính từ `Submissions.Count`. Dạng truy vấn được hỗ trợ là `{ assignments { ... } }`; đây là bộ thực thi tối giản cho bài tập, không phải parser GraphQL đầy đủ.

### Năm câu hỏi thiết kế

1. **Vì sao hai màn hình không dùng chung một payload đầy đủ?** Mỗi màn hình cần tập trường khác nhau. Màn hình sinh viên chỉ cần `id`, `title`, `isOpen`; bảng điều khiển giảng viên cần `id`, `title`, `dueDate`, `submissionCount`. GraphQL cho phép màn hình yêu cầu đúng phần dữ liệu cần dùng.
2. **GraphQL giải quyết over-fetching như thế nào trong ví dụ này?** REST trả toàn bộ thuộc tính bài tập, mô tả và danh sách submissions. Truy vấn sinh viên GraphQL chỉ trả ba trường được chọn, nên không truyền các thuộc tính màn hình không dùng.
3. **Vì sao `submissionCount` được tính ở API?** Màn hình chỉ cần số lượng, không cần nội dung từng submission. API tính `Submissions.Count` và trả số nguyên đó, giảm dữ liệu truyền và không lặp logic đếm ở client.
4. **Điều gì xảy ra khi client yêu cầu trường sai hoặc sai chữ hoa/thường?** Tên trường được đối chiếu chính xác với danh sách hỗ trợ. Ví dụ `score` và `Title` không hợp lệ, nên API trả HTTP 400 với `errors` thay vì âm thầm bỏ qua trường.
5. **Khi nào chọn REST, khi nào chọn GraphQL cho EduSubmit?** REST phù hợp với tài nguyên và payload ổn định, dễ cache, hoặc khi client thường cần toàn bộ bài tập. GraphQL phù hợp khi nhiều màn hình cần các tổ hợp trường khác nhau và muốn giảm dữ liệu dư; đổi lại cần quản lý parser, kiểm tra truy vấn và độ phức tạp tốt hơn khi hệ thống lớn. Hai endpoint trong bài cho phép đối chiếu trực tiếp.

### Vì sao dùng `Dictionary` và `JsonElement`?

- API dùng `Dictionary<string, object?>` để tạo object JSON chỉ gồm các key được chọn trong query. Cách này tự nhiên cho hình dạng phản hồi thay đổi theo màn hình, không cần tạo DTO riêng cho mọi tổ hợp trường.
- Client dùng `JsonElement` (được đọc từ `JsonDocument`) vì phản hồi GraphQL thay đổi theo query. Client kiểm tra `errors`, `data` và nội dung động mà không phải khai báo một kiểu C# cứng chứa mọi trường.
- Đây là lựa chọn phù hợp cho ví dụ học tập. Với API production, nên dùng schema và parser GraphQL chuẩn, DTO có kiểu rõ ràng, validation/giới hạn truy vấn và chính sách lỗi nhất quán.

## 4. Kiểm chứng thực tế

Đã build và chạy cả hai API cùng console client bằng .NET SDK 10.0.403. Kết quả byte là số byte chính xác của phần thân JSON nhận được bởi client; không tính header HTTP.

| Thao tác | Dự đoán | Kết quả thật | Giải thích |
|---|---|---|---|
| BookGraphql: truy vấn `{ books { id title } }` | 200 và chỉ có `id`, `title` | **200**; trả năm sách với đúng hai trường | Regex lấy trường; `ShapeBook` chỉ tạo các key được yêu cầu. |
| BookGraphql: yêu cầu trường `price` | 400 kèm `errors` | **400**; `Unsupported field(s): price.` | `price` không thuộc danh sách trường hỗ trợ. |
| BookGraphql: query rỗng | 400 kèm `errors` | **400**; `Query must not be empty.` | Kiểm tra rỗng được thực hiện trước phân tích cú pháp. |
| BookGraphql: GET `/graphql` | 405 | **405** | Chỉ đăng ký POST cho endpoint này. |
| EduSubmit: query sinh viên `id title isOpen` | 200, không trả mô tả/submissions | **200**; đúng ba trường cho mỗi bài tập | Client chỉ nhận các trường màn hình sinh viên yêu cầu. |
| EduSubmit: query giảng viên `id title dueDate submissionCount` | 200; ngày dạng `yyyy-MM-dd`, count là số | **200**; ngày ISO và lần lượt `2`, `1`, `0` submissions | `submissionCount` được tính từ danh sách mẫu. |
| EduSubmit: yêu cầu trường `score` | 400 kèm `errors` | **400**; `Unsupported field(s): score.` | Trường không được hỗ trợ bị từ chối rõ ràng. |
| EduSubmit: viết sai hoa thường `Title` | 400 kèm `errors` | **400**; `Unsupported field(s): Title.` | Tên trường được so khớp phân biệt hoa thường. |
| EduSubmit: POST thiếu Content-Type | 415 | **415** ở cả hai API | Request không khai báo JSON bị từ chối trước khi đọc query. |
| EduSubmit: REST đầy đủ so với GraphQL màn hình sinh viên | REST lớn hơn vì chứa nhiều thuộc tính | **REST 649 bytes; GraphQL 169 bytes; GraphQL ít hơn 480 bytes (74.0%)** | Đo trên body nhận được cho `GET /api/assignments` và query `{ assignments { id title isOpen } }`. |

Hai console client chạy thành công: BookGraphql trả 200 cho truy vấn rút gọn/đầy đủ và xử lý 400 của `price`; EduSubmit trả 200 cho hai màn hình và xử lý 400 của `score`. Các request âm bổ sung—query sai cú pháp, query rỗng, thiếu Content-Type và GET không hỗ trợ—đã được gửi trực tiếp tới API; mọi status thực tế khớp dự đoán trong bảng.

## 5. Build

```powershell
dotnet build .\Bai4\BookGraphql\BookGraphql.slnx
dotnet build .\Bai4\GraphqlSubmissionSystem\GraphqlSubmissionSystem.slnx
```

Kết quả kiểm chứng: cả hai solution **Build succeeded**, **0 Warning(s)**, **0 Error(s)**.

## 6. Pull Request

Tiêu đề yêu cầu: **`Bai4 - dtc245200858 - Dương Thị Khánh Linh`**. Các bước triển khai được chia thành các commit `Bai4 - B<n>: ...`; tạo PR từ nhánh bài tập lên `main` sau khi push nhánh lên fork.
