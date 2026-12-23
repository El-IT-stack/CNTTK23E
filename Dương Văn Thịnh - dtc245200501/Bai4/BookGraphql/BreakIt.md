# BookGraphql — Break it

Các truy vấn và dự đoán:

| Ca | Dự đoán trước khi chạy | Kết quả chạy thật |
|---|---|---|
| 1. `query { books { id title } }` | HTTP 200; trả 5 sách, mỗi sách chỉ có `id` và `title`. | Chưa nhận được HTTP response: Windows Application Control chặn chạy `BookGraphql.Api.exe` trong sandbox. |
| 2. `query { books { id title price } }` | HTTP 400; `errors` nêu trường `price` không hỗ trợ. | Chưa nhận được HTTP response: API bị chặn trước khi khởi động. |
| 3. POST body `{"query":""}` | HTTP 400; `errors` báo truy vấn rỗng. | Chưa nhận được HTTP response: API bị chặn trước khi khởi động. |
| 4. `query { books { id title }` | HTTP 400; `errors` báo thiếu dấu đóng `}`. | Chưa nhận được HTTP response: API bị chặn trước khi khởi động. |

Hai project build thành công. Lần chạy API để lấy kết quả HTTP bị hệ thống chặn bằng Application Control (`0x800711C7`), nên không ghi kết quả dự đoán thành kết quả thật. Có thể gửi bốn request trong `requests.http` sau khi chạy API trên máy phát triển không bị chính sách này chặn.
