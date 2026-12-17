# EduSubmit (`Bai4/EduSubmit`) — Bài 4 (Phần 3): GraphQL cho danh sách bài tập

## 1. Cấu trúc dự án

```text
EduSubmit/
├─ GraphqlSubmissionSystem.slnx
├─ .gitignore
├─ requests.http
├─ README.md
├─ screenshots/
│  └─ build-result.png
└─ src/
   ├─ Submission.GraphqlApi/
   │  ├─ Program.cs                 (Cổng 5000: GET /, GET /api/assignments, POST /graphql)
   │  └─ SimpleGraphqlExecutor.cs   (Kiểm tra 3 nấc + phân giải + BT1 maxPoints)
   └─ Submission.GraphqlClient/
      └─ Program.cs                 (2 màn hình + BT1 maxPoints + truy vấn lỗi + đo byte + BT3 benchmark 10x)
```

---

## 2. Thiết kế (5 câu hỏi thiết kế — Slide 52)

| # | Câu hỏi thiết kế | Trả lời cho EduSubmit GraphQL |
|---|---|---|
| ① | **Màn hình cần trường nào?** | **Danh sách sinh viên:** `id`, `title`, `isOpen`.<br>**Bảng điều khiển giảng viên:** `id`, `title`, `dueDate`, `submissionCount`.<br>**BT1 mở rộng:** thêm `maxPoints`. |
| ② | **Kiểu và quan hệ là gì?** | `type Assignment { id: ID!, title: String!, description: String, dueDate: String, isOpen: Boolean!, maxPoints: Int!, submissionCount: Int! }`. Mỗi `Assignment` có danh sách `List<SubmissionItem>` (`studentCode`, `status`). |
| ③ | **Điểm vào ở đâu?** | `type Query { assignments: [Assignment!]! }`, nhận qua một điểm cuối duy nhất `POST /graphql` (cùng với `GET /` giới thiệu dịch vụ và `GET /api/assignments` để đối chiếu REST). |
| ④ | **Resolver lấy dữ liệu từ đâu?** | Đọc trực tiếp từ danh sách trong bộ nhớ (`List<Assignment>`): 5 trường đọc thẳng thuộc tính (`id`, `title`, `description`, `isOpen`, `maxPoints`); `dueDate` định dạng `yyyy-MM-dd`; `submissionCount` là trường tính ra bằng `assignment.Submissions.Count`. |
| ⑤ | **Lỗi và giới hạn?** | Truy vấn rỗng, không đúng dạng `assignments { ... }`, hoặc có trường nằm ngoài `SupportedAssignmentFields` (phân biệt hoa–thường) → trả HTTP `400 Bad Request` kèm `{ "data": null, "errors": [...] }`. Truy vấn hợp lệ → trả HTTP `200 OK` kèm `{ "data": { "assignments": [...] }, "errors": null }`. Chưa hỗ trợ truy vấn lồng/argument trong bản tối giản. |

---

## 3. Giải thích kỹ thuật (Tiêu chí 3)

### 3.1. Vì sao dùng `Dictionary<string, object?>` ở máy chủ và `JsonElement?` ở máy khách?

- **Ở máy chủ (`ShapeAssignment` trả về `Dictionary<string, object?>`):**
  - Với REST, mỗi URL trả về một DTO/record cố định (mọi thuộc tính đều được tuần tự hóa ra JSON).
  - Với GraphQL, **hình dạng JSON trả về phụ thuộc vào tập trường máy khách chọn ở thời điểm chạy** (truy vấn 1 lấy 3 khóa, truy vấn 2 lấy 4 khóa). Dùng `Dictionary<string, object?>` cho phép chỉ thêm đúng các khóa có trong `requestedFields` rồi tuần tự hóa thành JSON — những trường không được hỏi sẽ **vắng mặt hoàn toàn** (không xuất hiện ngay cả với giá trị `null`).
- **Ở máy khách (`GraphqlResponse` dùng `JsonElement? Data`):**
  - Máy khách gửi nhiều truy vấn khác nhau (màn hình danh sách sinh viên, màn hình bảng điều khiển giảng viên, màn hình chỉ lấy `maxPoints`) tới cùng một `POST /graphql`.
  - Nếu ép kiểu cứng vào một C# DTO duy nhất sẽ mất tính linh hoạt hoặc tạo nhiều DTO dư thừa cho mỗi truy vấn. `JsonElement?` của `System.Text.Json` đọc được **mọi cấu trúc JSON động** mà không cần định nghĩa DTO cố định cho từng màn hình.

### 3.2. Chọn REST hay GraphQL cho EduSubmit?

EduSubmit **kết hợp cả hai** (không bỏ REST), đặt đúng cơ chế vào đúng màn hình dựa trên nhu cầu máy khách:
- **Giữ REST cho các thao tác cốt lõi:** tạo bài tập (`POST /api/assignments`), nộp bài (`POST /api/assignments/{id}/submissions`), đọc trạng thái một tài nguyên (`GET /api/submissions/{id}`) vì ranh giới tài nguyên rõ ràng, hợp đồng HTTP cố định (`201 Created`, `Location`), tải tệp `multipart`, và dễ tận dụng bộ nhớ đệm HTTP (ETag, `Cache-Control`, CDN).
- **Dùng GraphQL cho các màn hình tổng hợp / đa thiết bị:** danh sách bài tập gọn trên điện thoại (chỉ lấy `id`, `title`, `isOpen` — tiết kiệm ~65% kích thước gói tin so với REST trả cả `description` và mảng `submissions`) và bảng điều khiển giảng viên (cần `dueDate`, trường tính ra `submissionCount`, `gradedRate`, `lateStudents`) trên cùng một điểm cuối `POST /graphql` mà không làm phình URL phía máy chủ.

---

## 4. Cách chạy và kiểm thử (`requests.http`)

### Chạy hai tiến trình

**Terminal 1 — Máy chủ (`Submission.GraphqlApi`, cổng 5000):**
```powershell
dotnet run --project src/Submission.GraphqlApi --urls http://localhost:5000
```

**Terminal 2 — Máy khách (`Submission.GraphqlClient`):**
```powershell
dotnet run --project src/Submission.GraphqlClient -- http://localhost:5000
```

### Danh sách 12 ca kiểm thử trong [requests.http](requests.http) (yêu cầu ≥ 7 ca)

1. `GET /` → `200 OK` (thông tin dịch vụ)
2. `GET /api/assignments` → `200 OK` (REST đối chiếu trả đủ trường + mảng `submissions`)
3. `POST /graphql` với `id title isOpen` → `200 OK` (màn hình danh sách sinh viên)
4. `POST /graphql` với `id title dueDate submissionCount` → `200 OK` (bảng điều khiển giảng viên)
5. `POST /graphql` với `id title maxPoints` → `200 OK` (**BT1**)
6. `POST /graphql` với trường lạ `score` → `400 Bad Request` (`Truong khong ho tro: score`)
7. `POST /graphql` với `"query": ""` → `400 Bad Request` (`Truy van GraphQL khong duoc rong.`)
8. `POST /graphql` với sai hoa–thường `Title` → `400 Bad Request` (`Truong khong ho tro: Title`)
9. `POST /graphql` thiếu header `Content-Type: application/json` → `415 Unsupported Media Type`
10. `GET /graphql` → `405 Method Not Allowed`
11. `POST /graphql` truy vấn lồng `submissions { status }` → `400 Bad Request`
12. `POST /graphql` sai khóa JSON `{"q": "..."}` → `400 Bad Request`

---

## 5. Kết quả chạy & Ảnh chụp màn hình

### Kết quả `dotnet build` đã kiểm chứng

```text
Submission.GraphqlApi -> D:\Bai 4\EduSubmit\src\Submission.GraphqlApi\bin\Debug\net10.0\Submission.GraphqlApi.dll
Submission.GraphqlClient -> D:\Bai 4\EduSubmit\src\Submission.GraphqlClient\bin\Debug\net10.0\Submission.GraphqlClient.dll

Build succeeded.
    0 Warning(s)
    0 Error(s)
```

![Kết quả dotnet build EduSubmit](screenshots/build-result.png)

> **Lưu ý môi trường:** Trên máy đang chạy kiểm thử, chính sách **Windows Application Control (`0x800711C7`)** chặn thực thi trực tiếp các tệp `.dll`/`.exe` chưa ký số được biên dịch cục bộ, nên kết quả chạy runtime của Terminal 2 và các ca `requests.http` chưa thể thu chụp tự động tại đây. Khi chạy trên máy sinh viên (cho phép chạy binary .NET cục bộ / Visual Studio), chạy 2 lệnh Terminal ở Mục 4 và chụp màn hình Terminal 2 lưu vào `screenshots/` để dán bổ sung.

---

## 6. Bảng Phá thử (8 ca theo Slide 60, yêu cầu ≥ 4 dòng)

| Thao tác (`requests.http`) | Dự đoán | Kết quả đối chiếu (Slide 60 & logic code) | Giải thích |
|---|---|---|---|
| `{ assignments { Title } }` | Lỗi 400 vì sai chữ hoa `Title` | `400 Bad Request` — `"Truong khong ho tro: Title..."` | `SupportedAssignmentFields` so sánh bằng `StringComparer.Ordinal` (phân biệt hoa–thường). |
| `{ assignments { title submissions { status } } }` | Lỗi 400 vì có `{ }` lồng nhau | `400 Bad Request` — `"Truy van can co dang: query { assignments { id title } }."` | Regex `[A-Za-z\s]+?` chỉ khớp chữ cái và khoảng trắng bên trong `assignments { ... }`, không khớp `{` lồng. |
| `{ assignment(id: 1) { title } }` | Lỗi 400 vì chưa hỗ trợ `assignment(id)` | `400 Bad Request` — `"Truy van can co dang: ..."` | Bản tối giản chỉ nhận tên gốc `assignments` và không nhận tham số `(id: 1)`. |
| `{ assignments { id id title } }` | Thành công 200, khóa `id` chỉ xuất hiện 1 lần | `200 OK`, mỗi phần tử chỉ có 1 khóa `"id"` và `"title"` | `ParseAssignmentFields` gọi `.Distinct(StringComparer.Ordinal)` loại bỏ tên trường lặp. |
| `query { banana { id } assignments { id } }` | Thành công 200, bỏ qua `banana` | `200 OK`, trả về `assignments` gồm `id` | `Regex.Match` tìm đoạn `assignments { ... }` đầu tiên nên bỏ qua phần `banana`. Đây là lý do dự án thật dùng parser chuẩn (Hot Chocolate / GraphQL.NET). |
| `POST /graphql` thiếu `Content-Type` | Lỗi 415 Unsupported Media Type | `415 Unsupported Media Type` | Minimal API model binding mặc định yêu cầu `Content-Type: application/json`. |
| `GET /graphql?query=...` | Lỗi 405 Method Not Allowed | `405 Method Not Allowed` | Chỉ đăng ký `app.MapPost("/graphql", ...)`, không có `MapGet("/graphql", ...)`. |
| Thân `{"q": "..."}` | Lỗi 400 truy vấn rỗng | `400 Bad Request` — `"Truy van GraphQL khong duoc rong."` | `GraphqlRequest(string? Query)` không tìm thấy khóa `"query"` nên `Query == null` → chạm nấc 1. |

---

## 7. Quy trình Git & Pull Request (Tiêu chí 5)

Khi đưa vào repo fork của lớp (đảm bảo đã có `.gitignore` chặn `bin/`, `obj/`):

```powershell
git commit -m "Bai4 - B1: tao GraphqlSubmissionSystem"
git commit -m "Bai4 - B2: them Assignment, Submission va du lieu mau"
git commit -m "Bai4 - B3: them MapPost /graphql"
git commit -m "Bai4 - B4: cai dat SimpleGraphqlExecutor kiem tra 3 nac"
git commit -m "Bai4 - B5: cai dat ShapeAssignment, submissionCount va BT1 maxPoints"
git commit -m "Bai4 - B6: viet Submission.GraphqlClient cho 2 man hinh va xu ly loi"
git commit -m "Bai4 - B7: do kich thuoc byte REST vs GraphQL va BT3 benchmark"
git commit -m "Bai4 - B8: hoan thien requests.http, bang pha thu va README"
```

Tên Pull Request: `Bai4 - <MSSV> - <Họ tên>` (chỉ sửa trong thư mục `Bai4` của mình).
