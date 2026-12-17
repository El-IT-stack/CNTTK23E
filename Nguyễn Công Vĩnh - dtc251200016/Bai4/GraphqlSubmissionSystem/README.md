# Bài 4 – EduSubmit GraphQL (GraphqlSubmissionSystem)

- Sinh viên: Nguyễn Công Vĩnh – dtc251200016
- Máy chủ GraphQL tối giản cho hệ thống nộp bài EduSubmit (ASP.NET Core Minimal API, .NET 10, cổng 5000) và máy khách console dùng HttpClient.
- Một điểm cuối GraphQL duy nhất: `POST /graphql`, thân `{ "query": "..." }`, phản hồi `{ data, errors }`.
- Thêm điểm cuối kiểu REST `GET /api/assignments` (trả đủ mọi trường) để đo so sánh kích thước phản hồi.

## Khác BookGraphql ở đâu

1. Bộ thực thi nằm trong **lớp riêng** `SimpleGraphqlExecutor` (tệp `SimpleGraphqlExecutor.cs`), tạo **một lần** khi khởi động; `Program.cs` chỉ còn dữ liệu và điểm cuối.
2. Có **trường tính ra** `submissionCount`: dữ liệu không có sẵn, resolver đếm `Submissions.Count`.

## Cấu trúc thư mục

```
GraphqlSubmissionSystem/
├─ GraphqlSubmissionSystem.slnx
├─ requests.http                     15 ca kiểm thử (REST Client)
├─ README.md
└─ src/
   ├─ Submission.GraphqlApi/         Program.cs, SimpleGraphqlExecutor.cs (cổng 5000)
   └─ Submission.GraphqlClient/      Program.cs (3 truy vấn + đo byte)
```

## Cách chạy

Terminal 1 – máy chủ:

```
dotnet run --project src/Submission.GraphqlApi --urls http://localhost:5000
```

Terminal 2 – máy khách:

```
dotnet run --project src/Submission.GraphqlClient
```

## Lược đồ (SDL)

```graphql
type Assignment {
  id: ID!
  title: String!
  description: String!
  dueDate: String!        # định dạng yyyy-MM-dd
  isOpen: Boolean!
  maxPoints: Int!         # BT1
  submissionCount: Int!   # trường tính ra
}

type Query {
  assignments: [Assignment!]!
}
```

## Thiết kế: 5 câu hỏi

| # | Câu hỏi | Trả lời |
|---|---|---|
| 1 | Trường nào? | Danh sách cho sinh viên: `id, title, isOpen`. Bảng điều khiển giảng viên: `id, title, dueDate, submissionCount`. |
| 2 | Kiểu, quan hệ? | `Assignment { id, title, description, dueDate, isOpen, maxPoints, submissionCount }`; một Assignment có nhiều Submission (`studentCode`, `status`). |
| 3 | Điểm vào? | `Query.assignments` (chưa có tham số), gọi qua một điểm cuối `POST /graphql`. |
| 4 | Resolver? | `id, title, description, isOpen, maxPoints` đọc thẳng thuộc tính; `dueDate` định dạng `yyyy-MM-dd`; `submissionCount` đếm `Submissions.Count`. |
| 5 | Lỗi? | Truy vấn rỗng, sai dạng `assignments { ... }`, trường không hỗ trợ → `400` + `errors`. Hợp lệ → `200` + `data`. Máy khách kiểm tra mã trạng thái trước, lỗi thì in `errors`, không đọc `data`. |

## Kết quả chạy (máy khách)

```
Truy van gon cho danh sach bai tap
----------------------------------
{
  "assignments": [
    { "id": 1, "title": "Bai tap REST API", "isOpen": true },
    { "id": 2, "title": "Bai tap SignalR", "isOpen": true },
    { "id": 3, "title": "Bai tap GraphQL", "isOpen": false }
  ]
}

Truy van cho bang dieu khien giang vien
---------------------------------------
{
  "assignments": [
    { "id": 1, "title": "Bai tap REST API", "dueDate": "2026-03-15", "submissionCount": 2 },
    { "id": 2, "title": "Bai tap SignalR", "dueDate": "2026-03-22", "submissionCount": 1 },
    { "id": 3, "title": "Bai tap GraphQL", "dueDate": "2026-03-29", "submissionCount": 0 }
  ]
}

Truy van loi - truong khong ho tro
----------------------------------
Loi 400: Truong khong ho tro: score.

So sanh kich thuoc phan hoi cho man hinh danh sach
REST    GET /api/assignments : 641 byte (du moi truong)
GraphQL POST /graphql         : 188 byte (id, title, isOpen)
```

- Cùng một URL `POST /graphql`: màn hình danh sách nhận 3 khóa, bảng điều khiển nhận 4 khóa, truy vấn sai nhận lỗi 400.
- `submissionCount` = 2, 1, 0 do resolver đếm, máy khách không phải nhận cả mảng lượt nộp rồi tự đếm.

## Đo byte REST và GraphQL

| Cách gọi | Kích thước | Nội dung |
|---|---|---|
| REST `GET /api/assignments` | 641 byte | Đủ mọi trường, kể cả mảng `submissions` |
| GraphQL `POST /graphql` (`id title isOpen`) | 188 byte | Chỉ 3 trường màn hình cần |

GraphQL nhẹ hơn khoảng **71%**. Số khác với giáo trình (596 và 207) vì: REST có thêm `"maxPoints"` của BT1 (thêm 45 byte); GraphQL không còn khóa `"hasErrors"` nhờ `[JsonIgnore]` (bớt 18 byte). Càng nhiều bài tập và lượt nộp thì khoảng cách càng lớn, vì REST gửi cả mảng `submissions`.

## BT1: trường maxPoints

Thêm một trường phải sửa đủ 4 chỗ: `record Assignment` (`int MaxPoints`), dữ liệu mẫu (10, 10, 20), danh sách `SupportedAssignmentFields`, nhánh `"maxPoints" => assignment.MaxPoints` trong `ShapeAssignment`. Truy vấn `{ assignments { id title maxPoints } }` → 200, `maxPoints` = 10, 10, 20 (ca 7 trong requests.http).

## Các ca trong requests.http

| Ca | Yêu cầu | Kết quả |
|---|---|---|
| 1 | `GET /` | 200, `{ service, graphqlEndpoint, restEndpoint }` |
| 2 | `GET /api/assignments` | 200, đủ mọi trường (REST) |
| 3 | `{ assignments { id title } }` | 200, mỗi bài 2 khóa |
| 4 | `{ assignments { id score } }` | 400, trường không hỗ trợ: score |
| 5 | `"query": ""` | 400, truy vấn rỗng |
| 6 | `{ assignments { id title dueDate submissionCount } }` | 200, submissionCount = 2, 1, 0 |
| 7 | `{ assignments { id title maxPoints } }` | 200, maxPoints = 10, 10, 20 (BT1) |
| 8–15 | Phá thử | xem bảng dưới |

## Phá thử

| # | Thao tác | Dự đoán của em | Kết quả thật | Giải thích |
|---|---|---|---|---|
| 1 | `{ assignments { Title } }` | 200, em tưởng server không phân biệt hoa thường | 400 "Truong khong ho tro: Title." | Tên trường phân biệt hoa thường (`StringComparer.Ordinal`), nấc 3 chặn |
| 2 | `{ assignments { title submissions { status } } }` | 400, em nghĩ server chưa hiểu dạng lồng | 400 "Truy van can co dang…" | Regex chỉ nhận danh sách tên trường trong một cặp `{ }`; gặp `{` lồng thì không khớp, nấc 2 chặn. Chưa hỗ trợ truy vấn lồng (BT2) |
| 3 | `{ assignment(id: 1) { title } }` | 200, em tưởng server trả bài số 1 | 400 "Truy van can co dang…" | Chưa hỗ trợ argument; Regex tìm `assignments {` nhưng đây là `assignment(`, nấc 2 chặn |
| 4 | `{ assignments { id id title } }` | 400, em tưởng server báo lỗi trùng | 200, `id` chỉ xuất hiện một lần | `Distinct` bỏ trường trùng trước khi định hình |
| 5 | `query { banana { id } assignments { id } }` | 400, em tưởng `banana` lạ sẽ bị chặn | 200, chỉ trả `id`, bỏ qua `banana` | Regex chỉ tìm `assignments`, phần khác bị lờ đi. Thư viện thật (Hot Chocolate) sẽ báo lỗi: lý do nên dùng thư viện thật |
| 6 | POST thiếu header `Content-Type` | 415 | 415 Unsupported Media Type | Model binding cần `application/json` mới đọc thân thành `GraphqlRequest` (như Bài 2) |
| 7 | `GET /graphql?query=...` | 200, em tưởng GET cũng gọi được | 405 Method Not Allowed | Chỉ ánh xạ `MapPost("/graphql")`; yêu cầu không vào tới bộ thực thi |
| 8 | Thân `{ "q": "..." }` (sai tên khóa) | 400, truy vấn rỗng | 400 "Truy van GraphQL khong duoc rong." | Sai tên khóa nên `Query` = null, nấc 1 chặn |

## Giải thích thiết kế

- **Vì sao máy chủ dùng `Dictionary<string, object?>`:** `record Assignment` có cố định 7 thuộc tính, đổi sang JSON luôn ra đủ khóa. `Dictionary` chỉ có khóa nào được đặt vào, nên hình dạng JSON khớp đúng các trường truy vấn hỏi (`ShapeAssignment`); trường tính ra như `submissionCount` cũng đặt vào được dù record không có.
- **Vì sao máy khách dùng `JsonElement`:** hình dạng `data` do truy vấn quyết định (lúc 3 khóa, lúc 4 khóa), nên máy khách không dùng được một lớp cố định; `JsonElement` giữ được JSON bất kỳ.

## REST hay GraphQL cho EduSubmit

Chọn **cả hai**, theo từng loại màn hình:

- **REST** cho thao tác cốt lõi: tạo bài tập, nộp bài, đọc trạng thái một lượt nộp. Tài nguyên có ranh giới rõ, hợp đồng đơn giản, dùng được bộ nhớ đệm HTTP theo URL (trình duyệt, proxy, CDN), và tải tệp bài nộp lớn hợp với REST.
- **GraphQL** cho các màn hình ghép dữ liệu: danh sách cho sinh viên trên điện thoại và bảng điều khiển giảng viên. Mỗi màn hình cần một tổ hợp trường khác nhau, chỉ dùng một điểm cuối, không phải thêm `/summary` hay `/dashboard`; phản hồi nhẹ hơn (641 so với 188 byte), có trường tính ra `submissionCount`.
- Cái giá của GraphQL: máy chủ phải phân tích và kiểm tra truy vấn, khó đệm HTTP vì mọi thứ đi qua `POST /graphql`, và khi có truy vấn lồng (`submissions`) dễ gặp N+1, cần DataLoader.
