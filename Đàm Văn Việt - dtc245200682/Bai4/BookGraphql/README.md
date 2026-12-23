# BookGraphql

Đàm Văn Việt – dtc245200682  
Email: dtc245200682@ictu.edu.vn  
Ngày thực hành: 02/12/2026

## Chạy chương trình

Cần .NET SDK 10. Các lệnh dưới đây chạy từ thư mục Bai4:

```powershell
dotnet build BookGraphql/BookGraphql.slnx
```

Mở hai terminal, chạy máy chủ trước rồi chạy máy khách:

```powershell
# Terminal 1
dotnet run --project BookGraphql/src/BookGraphql.Api --no-launch-profile --urls http://localhost:5200
# Terminal 2
dotnet run --project BookGraphql/src/BookGraphql.Client -- http://localhost:5200
```

## Các bước thực hiện

1. Tạo solution BookGraphql và hai project API, Client.
2. Tạo record Book gồm id, title, author, year, genre và danh sách 5 sách mẫu.
3. Thêm GET / để xem thông tin dịch vụ, POST /graphql để nhận truy vấn.
4. Viết ParseBookFields dùng Regex lấy danh sách trường trong query.
5. Kiểm tra query rỗng, query sai dạng và tên trường không hỗ trợ.
6. Viết ShapeBook lấy các trường được chọn từ từng cuốn sách.
7. Trả phản hồi data khi thành công, errors khi truy vấn sai.
8. Viết client gửi ba truy vấn, chạy requests.http và ghi kết quả phá thử.

Danh sách rút gọn chỉ cần id và title; danh sách đầy đủ lấy thêm author, year, genre. Dữ liệu lưu trong bộ nhớ, lược đồ nằm ở [schema.graphql](schema.graphql).

ShapeBook dùng Dictionary để trường không được hỏi sẽ không xuất hiện trong JSON. Client đọc data bằng JsonElement vì hai truy vấn trả về hai hình dạng khác nhau. Khi có lỗi, client đọc mã HTTP và errors trước khi dùng data.

## Kết quả chạy

Build không có lỗi hoặc cảnh báo. Ba truy vấn của client cho kết quả:

| Truy vấn | Kết quả |
|---|---|
| `{ books { id title } }` | 200, trả 5 sách, mỗi sách có id và title; 240 byte. |
| `{ books { id title author year genre } }` | 200, mỗi sách có đủ 5 trường; 533 byte. |
| `{ books { id price } }` | 400, thông báo trường price không được hỗ trợ; 105 byte. |

Máy chủ chạy ở cổng 5200. Truy vấn đầu tiên chỉ trả id và title:

![Truy vấn rút gọn](anh/Screenshot%202026-12-02%20101449.png)

Truy vấn thứ hai trả đủ các trường của sách:

![Truy vấn đầy đủ](anh/Screenshot%202026-12-02%20101501.png)

Truy vấn cuối báo lỗi price. Client in thông báo rồi kết thúc, không bị dừng bởi exception:

![Truy vấn lỗi price](anh/Screenshot%202026-12-02%20101513.png)

Các request nằm trong [requests.http](requests.http). Log chạy: [build](../evidence/build-book.txt), [client](../evidence/client-book.txt).

## Phá thử

| Thao tác | Dự đoán | Kết quả chạy | Giải thích |
|---|---|---|---|
| Hỏi trường Title | 400 | 400, lỗi Title | Tên trường phân biệt chữ hoa, chữ thường. |
| `{ book(id: 3) { title } }` | 400 | 400, báo sai dạng | Parser Regex chưa hỗ trợ argument. |
| Gửi query rỗng | 400 | 400, khong duoc rong | Query bị từ chối trước khi lấy dữ liệu. |
| GET /graphql | 405 | 405, Allow: POST | Chương trình chỉ khai báo POST cho đường dẫn này. |
| POST không có Content-Type | 415 | 415, body rỗng | ASP.NET không đọc body thành GraphqlRequest. |
| Tắt máy chủ rồi chạy client | Báo lỗi kết nối | Báo kết nối bị từ chối, exit 1 | Client bắt lỗi HttpRequestException. |

[Dự đoán ban đầu](../THIET-KE.md) · [Kết quả HTTP](../evidence/results.json) · [Log khi máy chủ tắt](../evidence/offline-book.txt)

## Bài viết tay PI 4.2

Ba câu A, B, C lần lượt lấy tên sách thể loại Web, lấy chi tiết sách theo biến id và thêm sách mới:

![Bài viết tay PI 4.2](../exercises/anh/viettay.jpg)

Bản truy vấn: [queries.graphql](../exercises/queries.graphql). Phần này dùng lược đồ mở rộng trong đề; API BookGraphql ở trên chỉ hỗ trợ chọn trường của danh sách books.
