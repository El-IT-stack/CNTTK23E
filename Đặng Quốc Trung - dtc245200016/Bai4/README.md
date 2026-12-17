# Bài 4 – REST và GraphQL

- Họ tên: Đặng Quốc Trung
- MSSV: `dtc245200016`
- Lớp: CNTT K23E

Bài thực hành gồm hai hệ thống .NET 10 độc lập. BookGraphql minh họa selection
set trên danh sách sách. EduSubmit (`GraphqlSubmissionSystem`) so sánh REST với
GraphQL trên hệ thống bài tập/nộp bài, có resolver `submissionCount` và BT1
`maxPoints`.

## Cấu trúc

```text
Bai4/
├── BookGraphql/
│   ├── BookGraphql.slnx
│   ├── schema.graphql
│   ├── requests.http
│   └── src/{BookGraphql.Api,BookGraphql.Client}/
├── GraphqlSubmissionSystem/
│   ├── GraphqlSubmissionSystem.slnx
│   ├── schema.graphql
│   ├── requests.http
│   └── src/{Submission.GraphqlApi,Submission.GraphqlClient}/
└── anh/
```

Tài liệu chi tiết và request tái hiện:

- [BookGraphql README](BookGraphql/README.md) – [Book requests](BookGraphql/requests.http)
- [EduSubmit README](GraphqlSubmissionSystem/README.md) – [Edu requests](GraphqlSubmissionSystem/requests.http)

## Công nghệ

.NET 10, ASP.NET Core Minimal API, C# record, `HttpClient`,
`System.Text.Json`, `Regex` và REST Client `.http`. Bản học tập tự cài cơ chế
parse/validate/shape để quan sát luồng GraphQL, không cài GraphQL package ngoài.

## Build và chạy

Từ `Bai4`:

```powershell
dotnet build "BookGraphql/BookGraphql.slnx" --tl:off
dotnet build "GraphqlSubmissionSystem/GraphqlSubmissionSystem.slnx" --tl:off
```

BookGraphql, terminal 1 và 2:

```powershell
dotnet run --project BookGraphql/src/BookGraphql.Api --urls http://localhost:5200
dotnet run --project BookGraphql/src/BookGraphql.Client -- http://localhost:5200
```

EduSubmit, terminal 1 và 2:

```powershell
dotnet run --project GraphqlSubmissionSystem/src/Submission.GraphqlApi --urls http://localhost:5000
dotnet run --project GraphqlSubmissionSystem/src/Submission.GraphqlClient -- http://localhost:5000
```

## Kết quả xác minh thực tế

Kết quả dưới đây được quan sát khi build/chạy ngày 02/12/2026, không phải số
dự đoán.

| Hạng mục | Kết quả |
|---|---|
| BookGraphql.Api | PASS, 0 warning, 0 error |
| BookGraphql.Client | PASS, hai query 200 và query `price` 400 có kiểm soát |
| Book HTTP | 10/10 ca đạt mã dự đoán 200/400/405/415 |
| Submission.GraphqlApi | PASS, 0 warning, 0 error |
| Submission.GraphqlClient | PASS, hai query 200 và query `score` 400 có kiểm soát |
| Edu HTTP | 15/15 ca đạt, gồm đủ 8 ca phá thử |
| `submissionCount` | 2, 1, 0 – tính từ `Submissions.Count` |
| `maxPoints` | 10, 10, 20 |
| Client khi server tắt | Báo connection refused có kiểm soát, exit code 1 |

### Số byte REST/GraphQL

| Phản hồi cho màn hình sinh viên | Byte UTF-8 thực tế |
|---|---:|
| REST toàn bộ assignment | 661 |
| GraphQL chỉ `id title isOpen` | 189 |
| Tỷ lệ giảm | 71,41% |

GraphQL giảm byte do tránh trả description, dueDate, maxPoints và submissions
không được màn hình dùng. Đây là giảm payload, không phải bằng chứng rằng mọi
truy vấn GraphQL luôn nhanh hơn.

## Cơ chế GraphQL trong bài

`schema.graphql` mô tả kiểu và các field hợp lệ. `Query` là điểm vào đọc dữ
liệu. Resolver (`ShapeBook`, `ShapeAssignment`) nhận đối tượng nguồn và selection
set rồi dựng `Dictionary<string, object?>` chỉ có các khóa được yêu cầu.

GraphQL thường dùng một endpoint vì operation, field, argument và variable nằm
trong request body; thay vì URL quyết định hình dạng response, selection set do
client gửi quyết định. Trong code này, client đọc response bằng `JsonElement`
vì query khác nhau tạo JSON khác nhau. Client luôn xem `errors` trước `data` để
không diễn giải response lỗi như kết quả thành công.

## Các khái niệm thiết kế

- **Over-fetching:** server trả nhiều trường hơn màn hình cần. Ví dụ REST Edu
  trả submissions nhưng màn hình sinh viên chỉ dùng `id`, `title`, `isOpen`.
- **Under-fetching:** một response thiếu dữ liệu nên client phải gọi thêm nhiều
  endpoint, ví dụ lấy danh sách rồi gọi riêng số lượt nộp từng bài.
- **Phình endpoint:** tạo ngày càng nhiều URL chuyên biệt cho từng màn hình hay
  biến thể dữ liệu, làm API khó quản lý và version.
- **Schema:** hợp đồng kiểu và field. **Query:** operation đọc do client viết.
  **Resolver:** code lấy/tính dữ liệu cho field.
- `Dictionary<string, object?>` phù hợp với response động theo field; DTO cố
  định sẽ dễ trả thừa hoặc cần rất nhiều lớp cho mọi selection set.

## Khi dùng REST và khi dùng GraphQL

EduSubmit nên dùng REST cho tài nguyên/luồng ổn định, tải tệp bài làm, cache HTTP
đơn giản và tích hợp cũ. GraphQL phù hợp cho nhiều màn hình cần các tổ hợp field
khác nhau, dashboard tổng hợp và giảm over-fetching/under-fetching. Thêm GraphQL
không phải lý do xóa REST: hai giao diện giải quyết nhu cầu khác nhau và có thể
cùng gọi một tầng nghiệp vụ.

Regex trong bài chỉ tìm selection set phẳng. Nó không xử lý đầy đủ nested query,
AST, alias, fragment, directive, variable hay mutation và thậm chí bỏ qua root
`banana` trong ca phá thử. Hệ thống thật có thể dùng Hot Chocolate hoặc
GraphQL.NET để khai báo schema/type, ánh xạ resolver, validation, authorization,
DataLoader và tuân thủ chuẩn phản hồi lỗi.

## Ba câu hỏi đầu giờ

Theo ba chủ đề mở đầu được yêu cầu trong đặc tả:

1. **Vấn đề khi một REST response phục vụ nhiều màn hình là gì?** Dễ
   over-fetching; nếu tách quá nhiều URL chuyên biệt lại dẫn đến phình endpoint.
2. **GraphQL giúp client lấy đúng dữ liệu thế nào?** Client gửi selection set;
   validator kiểm tra field và resolver chỉ dựng các trường đó trong `data`.
3. **GraphQL có thay thế hoàn toàn REST không?** Không. Lựa chọn dựa trên use
   case; EduSubmit giữ cả `/api/assignments` và `/graphql`.

## Tái hiện trường hợp lỗi

1. Chạy API tương ứng.
2. Mở file `requests.http` trong VS Code và bấm **Send Request** ở query
   `price`/`score`, query rỗng, `Title`, thiếu Content-Type và GET `/graphql`.
3. Quan sát HTTP 400/415/405 cùng JSON `errors`.
4. Để kiểm tra mất kết nối, dừng API bằng `Ctrl+C`, chạy lại client; client sẽ
   in `Khong the ket noi may chu...` và không phát sinh stack trace mất kiểm soát.

## Minh chứng kiểm thử thực tế

17 ảnh PNG được chụp từ cửa sổ PowerShell khi chạy hai solution và gửi request
tới API trên `localhost`. Mỗi ca được đối chiếu với mã HTTP dự kiến trước khi
chụp. Hai client đều trả lần lượt 200, 200 và 400 cho ba truy vấn.
Mở từng nhóm bên dưới để xem ảnh ngay trong README.

### BookGraphql

<details>
<summary>Xem 7 ảnh BookGraphql</summary>

| Minh chứng | Ảnh |
|---|---|
| Build cả hai project, 0 lỗi | ![bookgraph-build.png](anh/bookgraph-build.png) |
| API lắng nghe cổng 5200 và trả HTTP 200 | ![bookgraph-server.png](anh/bookgraph-server.png) |
| Client chạy ba truy vấn | ![bookgraph-client-3query.png](anh/bookgraph-client-3query.png) |
| Query gọn chỉ có `id` và `title` | ![bookgraph-query-compact.png](anh/bookgraph-query-compact.png) |
| Query đủ năm trường | ![bookgraph-query-full.png](anh/bookgraph-query-full.png) |
| Trường `price` trả HTTP 400 và `errors` | ![bookgraph-query-invalid.png](anh/bookgraph-query-invalid.png) |
| Bảy tình huống phá thử và tổng 10/10 ca HTTP | ![bookgraph-pha-thu.png](anh/bookgraph-pha-thu.png) |

</details>

### EduSubmit

<details>
<summary>Xem 10 ảnh EduSubmit</summary>

| Minh chứng | Ảnh |
|---|---|
| Build cả hai project, 0 lỗi | ![edugraph-build.png](anh/edugraph-build.png) |
| API lắng nghe cổng 5000 và trả HTTP 200 | ![edugraph-server.png](anh/edugraph-server.png) |
| Client chạy ba truy vấn | ![edugraph-client-3query.png](anh/edugraph-client-3query.png) |
| Query sinh viên lấy `id`, `title`, `isOpen` | ![edugraph-query-student.png](anh/edugraph-query-student.png) |
| Query dashboard lấy bốn trường | ![edugraph-query-dashboard.png](anh/edugraph-query-dashboard.png) |
| Trường `score` trả HTTP 400 và `errors` | ![edugraph-query-invalid.png](anh/edugraph-query-invalid.png) |
| `submissionCount` khớp số lượt nộp trong REST | ![edugraph-submissioncount.png](anh/edugraph-submissioncount.png) |
| REST 661 byte và GraphQL 189 byte, giảm 71,41% | ![edugraph-so-sanh-byte.png](anh/edugraph-so-sanh-byte.png) |
| `maxPoints` lần lượt là 10, 10, 20 | ![edugraph-maxpoints.png](anh/edugraph-maxpoints.png) |
| Tám tình huống phá thử và tổng 15/15 ca HTTP | ![edugraph-pha-thu.png](anh/edugraph-pha-thu.png) |

</details>

Khi cần chụp lại, mở PowerShell trong `Bai4` trên desktop Windows và chạy lệnh
dưới đây. Script dùng cổng 5200 và 5000, đồng thời ghi lại 17 ảnh trong `anh/`.

```powershell
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\capture-bai4.ps1
```
