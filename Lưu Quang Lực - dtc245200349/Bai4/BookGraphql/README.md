# BookGraphql - Bài 4

Lưu Quang Lực - dtc245200349. .NET 10, không cần gói NuGet ngoài framework.

## Chạy hai tiến trình

Mở terminal tại thư mục này, chạy:

```powershell
dotnet build BookGraphql.slnx -m:1 --tl:off
dotnet run --no-build --no-launch-profile --project src/BookGraphql.Api --urls http://localhost:5200
```

Terminal thứ hai:

```powershell
dotnet run --no-build --project src/BookGraphql.Client -- http://localhost:5200
```

Hoặc nhấn `Chay-BookGraphql.cmd` ở thư mục Bai4. Dùng extension REST Client trong VS Code để gửi từng ca trong [requests.http](requests.http).

## Thiết kế

1. **Trường:** màn hình gọn chọn id/title; màn hình đủ chọn thêm author/year/genre.
2. **Kiểu:** `Book` có năm thuộc tính; `schema.graphql` mô tả hợp đồng và `Query.books`.
3. **Điểm vào:** POST `/graphql`, JSON có khóa `query`; GET `/` giới thiệu dịch vụ.
4. **Resolver:** `Shape` dùng Dictionary chỉ thêm khóa được hỏi; không gửi các khóa không được chọn với giá trị null.
5. **Lỗi:** rỗng → kiểm tra dạng → kiểm tra trường theo Ordinal → mới phân giải. Hợp lệ 200/data, sai 400/errors. `[JsonIgnore]` ngăn `hasErrors` lọt vào JSON.

`Dictionary<string, object?>` cho phép thay đổi tập khóa trả về. `JsonElement?` giúp máy khách đọc những hình dạng JSON khác nhau mà không cần một DTO cố định. Máy khách kiểm tra HTTP rồi errors trước khi dùng data, bắt lỗi kết nối/timeout/JSON; truy vấn lỗi dự kiến không làm chương trình sập.

## Kết quả chạy

Build thành công, 0 cảnh báo, 0 lỗi. Có 5 sách. Hai truy vấn đầu trả HTTP 200 với đúng 2 hoặc 5 khóa; truy vấn `price` trả 400 và errors. Log đầy đủ: [book-client.txt](../evidence/book-client.txt). Minh chứng máy chủ tắt: [network-error](../evidence/BookGraphql.Client-network-error.txt).

## Phá thử: dự đoán trước, chạy sau

Các dự đoán được lưu trong [predictions.json](../evidence/predictions.json) trước khi chạy HTTP; kết quả trong [results.json](../evidence/results.json). Đây là dự đoán của lần thực nghiệm tự động, không phải bài viết tay của sinh viên.

| Thao tác | Dự đoán trước khi chạy | Kết quả chạy thật | Giải thích |
|---|---|---|---|
| `{ books { Title } }` | HTTP 400 | HTTP 400: Truong khong ho tro: Title. | So sanh truong Ordinal |
| `{ book(id: 3) { title } }` | HTTP 400 | HTTP 400: Truy van can co dang: query { books { id title } }. | Regex chi hieu books khong tham so |
| Query rong | HTTP 400 | HTTP 400: Truy van GraphQL khong duoc rong. | Kiem tra string.IsNullOrWhiteSpace |
| GET graphql | HTTP 405 | HTTP 405 | Chi MapPost |
| Thieu Content-Type | HTTP 415 | HTTP 415 | Model binding can JSON |


Tắt máy chủ rồi chạy máy khách: báo `Loi ket noi`, exit code 1, không có Unhandled exception.

## PI 4.2: ba truy vấn A/B/C

Xem [PI-4.2-viet-tay.graphql](PI-4.2-viet-tay.graphql). **Cần sinh viên tự chép tay và chụp ảnh** theo slide 47. Đây là truy vấn cho lược đồ mở rộng, không phải tính năng đã cài trong executor cơ bản.

## Giới hạn

Regex không phải parser GraphQL chuẩn: chưa hỗ trợ argument, variable, mutation, alias, fragment hoặc lồng. Nó có thể chấp nhận truy vấn thiếu ngoặc ngoài, bỏ qua trường gốc khác và không phân biệt hoa thường tên gốc. Các hành vi đó được ghi nhận trong kiểm tra, không gọi là kiểm tra cú pháp đầy đủ. Không dùng bản này cho production. Bản đáp án giản lược dùng errors là mảng chuỗi, không phải cấu trúc lỗi GraphQL tiêu chuẩn.

## Ảnh minh chứng

Ảnh chụp VS Code đang mở bản tóm tắt từ kết quả HTTP thật; log gốc được giữ kèm để đối chiếu.

![Hai hình dạng dữ liệu và truy vấn lỗi](../evidence/book-queries.jpg)

![Build hai solution](../evidence/build.jpg)
