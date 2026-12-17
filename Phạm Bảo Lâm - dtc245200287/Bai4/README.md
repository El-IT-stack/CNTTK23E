# Bài 4 — REST và GraphQL

**Sinh viên:** Phạm Bảo Lâm — **MSSV:** dtc245200287  
**Giảng viên:** TS. Dương Thu Mây  
**Nền tảng:** .NET 10, ASP.NET Core Minimal API, không dùng thư viện GraphQL bên ngoài.

## Cấu trúc

- `BookGraphql/`: API GraphQL tối giản chạy cổng `5200` và console client.
- `GraphqlSubmissionSystem/`: EduSubmit REST/GraphQL chạy cổng `5000` và console client.
- `.gitignore`: loại trừ `bin/` và `obj/` trong phạm vi bài nộp.

## Phần 1 — BookGraphql

API dùng một record `Book(int Id, string Title, string Author, int Year, string Genre)` và năm sách mẫu trong bộ nhớ. `GET /` trả `service` cùng `graphqlEndpoint`; `POST /graphql` nhận JSON có khóa `query`. `ParseBookFields` dùng Regex cho cú pháp nhỏ `{ books { ... } }`; `ExecuteQuery` kiểm tra truy vấn rỗng, cú pháp/điểm vào, rồi trường có nằm trong tập hỗ trợ không. `ShapeBook` chỉ đưa các trường được yêu cầu vào kết quả.

Máy khách gửi ba truy vấn cùng endpoint:

1. Rút gọn: `id`, `title`.
2. Đầy đủ: `id`, `title`, `author`, `year`, `genre`.
3. Có trường `price` không hỗ trợ: API trả `400` và `errors`; client in status/lỗi và không đọc `data`.

Chạy tại thư mục `Bai4`:

```powershell
dotnet build .\BookGraphql\BookGraphql.slnx
dotnet run --project .\BookGraphql\src\BookGraphql.Api
```

Mở terminal khác:

```powershell
dotnet run --project .\BookGraphql\src\BookGraphql.Client
```

Các ca HTTP đã kiểm thử được ghi trong [BookGraphql/requests.http](./BookGraphql/requests.http). Regex chỉ phục vụ bài thực hành, không phải GraphQL parser đầy đủ; chưa hỗ trợ biến, argument, alias hay selection lồng nhau.

## Phần 2 — EduSubmit GraphQL

`Assignment` có `Id`, `Title`, `Description`, `DueDate`, `IsOpen`, danh sách `Submissions` và `MaxPoints` (BT1). `Submission` có `StudentCode` và `Status`. API khởi tạo ba bài tập; `GET /api/assignments` trả danh sách REST đầy đủ để so sánh. Một instance `SimpleGraphqlExecutor` được tạo cùng dữ liệu và dùng cho các yêu cầu `POST /graphql`.

Executor hỗ trợ `id`, `title`, `description`, `dueDate`, `isOpen`, `maxPoints` và `submissionCount`. Ngày được định dạng `yyyy-MM-dd`; `submissionCount` được tính từ `Submissions.Count`. Lỗi truy vấn rỗng, sai dạng hoặc có trường không hỗ trợ trả `400` cùng mảng `errors`; yêu cầu hợp lệ trả `200` và `data`.

Chạy tại thư mục `Bai4`:

```powershell
dotnet build .\GraphqlSubmissionSystem\GraphqlSubmissionSystem.slnx
dotnet run --project .\GraphqlSubmissionSystem\src\Submission.GraphqlApi
```

Mở terminal khác:

```powershell
dotnet run --project .\GraphqlSubmissionSystem\src\Submission.GraphqlClient
```

Các ca HTTP đã kiểm thử được ghi trong [GraphqlSubmissionSystem/requests.http](./GraphqlSubmissionSystem/requests.http).

## Năm câu hỏi thiết kế

1. **Màn hình cần trường nào?** Danh sách cho sinh viên cần `id`, `title`, `isOpen`. Bảng điều khiển giảng viên cần `id`, `title`, `dueDate`, `submissionCount`. Client gửi riêng truy vấn cho từng màn hình.
2. **Kiểu và quan hệ là gì?** `Assignment` chứa các trường scalar kể trên cùng `maxPoints`; một `Assignment` có nhiều `Submission` trong bộ nhớ. Lược đồ rút gọn cho các truy vấn hiện tại:

   ```graphql
   type Assignment {
     id: ID!
     title: String!
     description: String!
     dueDate: String!
     isOpen: Boolean!
     maxPoints: Int!
     submissionCount: Int!
   }

   type Query {
     assignments: [Assignment!]!
   }
   ```

   Quan hệ `Submissions` nằm trong model; endpoint bài tập này chỉ phơi bày số lượng qua `submissionCount`, chưa hỗ trợ selection lồng.
3. **Điểm vào ở đâu?** Truy vấn đọc là `Query.assignments`, không nhận argument trong phiên bản này. HTTP endpoint là `POST /graphql`. `GET /api/assignments` được giữ để đối chiếu REST.
4. **Resolver lấy dữ liệu từ đâu?** `SimpleGraphqlExecutor` dùng danh sách `Assignment` trong bộ nhớ. Các trường thông thường đọc từ thuộc tính; `dueDate` được định dạng ISO `yyyy-MM-dd`; `submissionCount` được tính từ số phần tử `Submissions`.
5. **Lỗi và giới hạn được xử lý thế nào?** Query rỗng, sai cấu trúc và trường không được hỗ trợ trả `400` với `errors`; query đúng trả `200` với `data`. `GET /graphql` không được map nên trả `405`; POST không có `Content-Type: application/json` trả `415`.

### Vì sao dùng `Dictionary` và `JsonElement`?

- `Dictionary<string, object?>` cho phép tạo đối tượng JSON theo chính các trường client chọn. Nhờ vậy response không chứa các khóa thừa hoặc các khóa không được hỏi (thay vì luôn serialize một DTO đầy đủ với các giá trị null). Danh sách trường cho phép được kiểm tra trước, rồi `switch` ánh xạ từng khóa; không dùng reflection để lấy dữ liệu tùy ý.
- `JsonElement` phù hợp với response GraphQL có hình dạng thay đổi theo query. Console client có thể kiểm tra `errors`, rồi mới đọc `data` mà không cần một DTO cố định cho cả màn hình danh sách và dashboard. Client cũng xử lý status lỗi và lỗi kết nối trước khi dùng dữ liệu.

### Chọn REST hay GraphQL cho EduSubmit?

Dùng REST cho thao tác cốt lõi và các resource có URL rõ ràng, cần tận dụng semantics/cache HTTP hoặc có representation ổn định. Dùng GraphQL cho các màn hình đọc/tổng hợp có nhu cầu trường khác nhau: client mô tả đúng dữ liệu cần, giảm over-fetching và có thể gộp dữ liệu cho một màn hình trong một lần gọi. Hai kiểu có thể cùng tồn tại; GraphQL không bắt buộc thay REST. Bản executor này cố ý tối giản, nên ứng dụng thực tế cần parser/lược đồ chuẩn cùng giới hạn truy vấn và cơ chế cache phù hợp.

## Kết quả chạy thực tế

Đã chạy hai API đồng thời trên `localhost:5200` và `localhost:5000`, gọi hai console client, rồi thử trực tiếp các request qua HTTP. Hai solution build thành công, mỗi solution **0 Warning(s), 0 Error(s)**. Client hiển thị hai response GraphQL thành công, in lỗi trường không hỗ trợ, và tiếp tục chạy khi endpoint không mở (Connection refused).

### EduSubmit: hai màn hình và lỗi

- **Danh sách sinh viên:** HTTP `200`; ba bài tập chỉ có `id`, `title`, `isOpen`.
- **Bảng điều khiển giảng viên:** HTTP `200`; ba bài tập có `id`, `title`, `dueDate`, `submissionCount`. Các số đếm lần lượt là `2`, `1`, `0`.
- **Truy vấn `score`:** HTTP `400`; `errors` chứa `Truong khong ho tro: score.`
- **BT1 `maxPoints`:** HTTP `200`; các giá trị lần lượt là `10`, `15`, `20`.

Đo số byte nội dung response UTF-8 bằng chính client (`ReadAsByteArrayAsync`), không tính header HTTP hoặc request body:

| Response cho màn hình danh sách | Byte |
|---|---:|
| REST `GET /api/assignments` (đủ các trường và submissions) | 660 |
| GraphQL `POST /graphql` (chỉ `id`, `title`, `isOpen`) | 175 |
| GraphQL giảm so với REST | 485 |

Đây là số đo cho ba bản ghi mẫu hiện tại; thay đổi dữ liệu sẽ thay đổi số byte.

### Bảng phá thử

| Thao tác | Dự đoán | Kết quả thật | Giải thích |
|---|---|---|---|
| `POST /graphql` với `{ assignments { id title isOpen } }` | `200`, mỗi phần tử chỉ có ba trường được chọn | `200`; cả ba đối tượng chỉ có `id`, `title`, `isOpen` | `ShapeAssignment` định hình từng phần tử theo danh sách trường |
| Hỏi trường lạ `score` | `400` và `errors` | `400`; `Truong khong ho tro: score.` | Trường không có trong tập lược đồ hỗ trợ |
| Gửi `"query": ""` | `400` và `errors` | `400`; `Truy van GraphQL khong duoc rong.` | Bị từ chối ở kiểm tra query rỗng |
| Hỏi `Title` sai hoa thường | `400` và `errors` | `400`; `Truong khong ho tro: Title.` | Tên trường được so sánh phân biệt hoa thường |
| Gửi query sai dạng `assignment(id: 1)` | `400` và `errors` | `400`; lỗi yêu cầu dạng `assignments { ... }` | Bộ phân tích chỉ chấp nhận root `assignments` không argument |
| Gọi `GET /graphql` | `405 Method Not Allowed` | `405` | API chỉ map `POST /graphql` |
| POST JSON nhưng bỏ Content-Type | `415 Unsupported Media Type` | `415` | ASP.NET Core không bind body JSON nếu thiếu media type phù hợp |

BookGraphql cũng đã kiểm chứng: query rút gọn và đầy đủ trả `200`; `price` và query rỗng trả `400 + errors`; `GET /graphql` trả `405`; thiếu Content-Type trả `415`.

## Build, commit và PR

`bin/` và `obj/` bị loại khỏi git. Đã tạo các commit theo từng bước (tổng cộng 9):

1. `Bai4 - B1: tao hai solution .NET 10`
2. `Bai4 - B2: xay dung BookGraphql API`
3. `Bai4 - B3: tao BookGraphql client`
4. `Bai4 - B4: them ca kiem thu BookGraphql`
5. `Bai4 - B5: them EduSubmit GraphQL API`
6. `Bai4 - B6: tao GraphQL client va do dung luong`
7. `Bai4 - B7: them ca kiem thu EduSubmit`
8. `Bai4 - B8: bao status HTTP tren client`
9. `Bai4 - B9: hoan thien README va ket qua thuc nghiem`

**Tiêu đề PR đề xuất:** `Bai4 - dtc245200287 - Phạm Bảo Lâm`
