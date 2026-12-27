# Bài 7 — Event-driven và pub/sub với RabbitMQ

**Sinh viên:** Đàm Văn Việt

**MSSV:** dtc245200682

**GitHub:** Viet0810

**Email:** dtc245200682@ictu.edu.vn

Bài thực hành gồm PubSubDemo và hệ thống nộp bài, chấm bài, nhận kết quả qua SignalR.

## 1. Cấu trúc thư mục

```text
Đàm Văn Việt - dtc245200682/
└── Bai7/
    ├── PubSubDemo/
    │   ├── PubSubDemo.slnx
    │   └── src/
    │       ├── EventContracts/
    │       ├── EventPublisher/
    │       └── EventSubscriber/
    ├── EventDrivenNotificationSystem/
    │   ├── EventDrivenNotificationSystem.slnx
    │   ├── requests.http
    │   └── src/
    │       ├── EduSubmit.Contracts/
    │       ├── Submission.Api/
    │       ├── Grading.Worker/
    │       ├── Notification.Api/
    │       ├── Submission.RealtimeClient/
    │       └── Analytics.Worker/
    ├── anh/                       # Ảnh chạy chương trình và phá thử
    └── README.md
```

## 2. Chuẩn bị môi trường

Máy thực hành dùng Windows, PowerShell, .NET SDK 10, Docker Desktop và VS Code.
Kiểm tra công cụ và cài extension REST Client:

```powershell
dotnet --version
docker version
code --install-extension humao.rest-client
```

Mở Docker Desktop, chạy RabbitMQ trong một terminal riêng:

```powershell
docker run --name edusubmit-rabbitmq --hostname rmq-dtc245200682 --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management
```

Nếu container đã chạy thì không chạy lại lệnh trên. Giữ terminal Docker mở trong
suốt buổi thực hành. Truy cập <http://localhost:15672>, đăng nhập `guest / guest`.

![B1 — RabbitMQ với hostname theo MSSV](anh/B1.png)

Các lệnh sau chạy từ thư mục `Bai7`. Trên máy thực hành:

```powershell
cd D:\ptudpt\bai7
dotnet build .\PubSubDemo
dotnet build .\EventDrivenNotificationSystem
```

Khi dùng máy khác, thay đường dẫn bằng thư mục `Bai7` đã giải nén. Dừng chương
trình bằng **Ctrl+C** trước khi build lại để tránh lỗi khóa file.
## 3. Chạy PubSubDemo

Mở bốn terminal tại thư mục `Bai7`. Chạy ba subscriber trước, mỗi dòng ở một
terminal riêng:

```powershell
# Terminal 1
dotnet run --no-build --project .\PubSubDemo\src\EventSubscriber -- "order.*"
```

```powershell
# Terminal 2
dotnet run --no-build --project .\PubSubDemo\src\EventSubscriber -- "user.*"
```

```powershell
# Terminal 3
dotnet run --no-build --project .\PubSubDemo\src\EventSubscriber -- "#"
```

Đợi cả ba hiện `Dang lang nghe`, rồi phát sự kiện ở terminal thứ tư:

```powershell
dotnet run --no-build --project .\PubSubDemo\src\EventPublisher
```

| Subscriber | Sự kiện nhận được | Số lượng |
|---|---|---:|
| `order.*` | `order.created`, `order.paid`, `order.shipped` | 3 |
| `user.*` | `user.registered`, `user.updated` | 2 |
| `#` | Cả năm sự kiện | 5 |

![B2 — Ba subscriber nhận 3, 2 và 5 sự kiện](anh/B2.png)

Giữ subscriber chạy, mở **Exchanges → demo.events → Bindings** để kiểm tra:

![B3 — Ba bindings của demo.events](anh/B3.png)

Kiểm tra thêm bằng terminal publisher:

```powershell
dotnet run --no-build --project .\PubSubDemo\src\EventPublisher -- dup
dotnet run --no-build --project .\PubSubDemo\src\EventPublisher -- v2
```

Với `dup`, subscriber nhận một lần và in `Bo qua trung lap` cho bản thứ hai cùng
EventId. Với `v2`, subscriber nhận được sự kiện phiên bản `2.0`.

## 4. Chạy hệ thống nộp bài

Dùng bốn terminal riêng. Chạy lần lượt, đợi ba dịch vụ sẵn sàng rồi mới chạy client:

```powershell
# Terminal 1 — Submission.Api, cổng 5200
dotnet run --no-build --project .\EventDrivenNotificationSystem\src\Submission.Api --launch-profile http
```

```powershell
# Terminal 2 — Notification.Api, cổng 5300
dotnet run --no-build --project .\EventDrivenNotificationSystem\src\Notification.Api --launch-profile http
```

```powershell
# Terminal 3 — Grading.Worker
dotnet run --no-build --project .\EventDrivenNotificationSystem\src\Grading.Worker
```

```powershell
# Terminal 4 — Submission.RealtimeClient
dotnet run --no-build --project .\EventDrivenNotificationSystem\src\Submission.RealtimeClient
```

Client kết nối SignalR, nộp bài và chờ kết quả. Lần chạy trong ảnh nhận mã bài
`68201`, trạng thái ban đầu `Processing`; khoảng hai giây sau nhận thông báo
chấm xong với `score=8`.

![B4 — Bốn thành phần chạy cùng lúc](anh/B4.png)

Mở **Connections** trên RabbitMQ để kiểm tra kết nối của worker và Notification:

![B5 — Các kết nối mang MSSV](anh/B5.png)

Mã bài bắt đầu từ `68201` sau mỗi lần khởi động Submission.Api và tăng theo từng
lần nộp. Dùng mã trả về thực tế khi tra cứu kết quả.

## 5. Kiểm thử bằng requests.http

Giữ API, Notification và worker chạy. Mở file:

```powershell
code .\EventDrivenNotificationSystem\requests.http
```

Bấm **Send Request** theo từng ca. Ca 3 lưu phản hồi dưới tên `submit`; ca 4 và
ca 5 tự lấy mã bài từ phản hồi đó. Đợi ít nhất ba giây sau ca 3 trước khi gửi ca 5.

| Ca | Thao tác | Kết quả |
|---|---|---|
| 1 | GET trang gốc Submission.Api | `200 OK` |
| 2 | GET trang gốc Notification.Api | `200 OK`, đúng MSSV |
| 3 | POST bài nộp | `202 Accepted`, `Processing` |
| 4 | GET trạng thái bài nộp | `200 OK`, `Processing` |
| 5 | GET thông báo sau khi chấm | `200 OK`, `Graded`, `score=8` |
| 6 | GET thông báo của bài không tồn tại | `404 Not Found` |
| 7 | GET trạng thái bài không tồn tại | `404 Not Found` |
| 8 | POST JSON hỏng | `400 Bad Request` |
| 9 | POST SignalR negotiate | `200 OK`, có `connectionId` |
| 10 | POST dữ liệu rỗng | `400 Bad Request` |

Ảnh ca 5 ghi nhận bài `68202`, đúng MSSV và điểm 8:

![B6 — Phản hồi 200 Graded trong REST Client](anh/B6.png)

## 6. Các ca phá thử

### PT1 — Routing key ba cấp

Chạy `order` và `orderhash` ở hai terminal riêng. Đợi chúng sẵn sàng, rồi chạy
`pt1` ở terminal publisher:

```powershell
# Terminal 1
dotnet run --no-build --project .\PubSubDemo\src\EventSubscriber -- "order.*"
# Terminal 2
dotnet run --no-build --project .\PubSubDemo\src\EventSubscriber -- "order.#"
# Terminal 3, chạy sau khi hai subscriber sẵn sàng
dotnet run --no-build --project .\PubSubDemo\src\EventPublisher -- order.created.v2
```

Kết quả: `order.#` nhận `order.created.v2` với mã `EVT-0682-83324c`, còn
`order.*` không nhận sự kiện đó.

![PT1 — Kết quả hai subscriber](anh/PT1.png)

### PT2 — Tắt và bật lại Notification.Api

1. Chạy API, Notification và worker.
2. Nhấn **Ctrl+C** tại terminal Notification.
3. Gửi ca 3 trong `requests.http` hai lần, đợi worker chấm xong.
4. Xem hàng đợi `edusubmit.notifications.submission-graded` trên RabbitMQ.

Trong ảnh, worker đã chấm bài `68212` và `68213`, hai sự kiện chờ với `Ready=2`.

![PT2a — Hai sự kiện chờ khi Notification.Api dừng](anh/PT2a.png)

Bật lại Notification:

```powershell
dotnet run --no-build --project .\EventDrivenNotificationSystem\src\Notification.Api --launch-profile http
```

Dịch vụ nhận lại hai sự kiện; hàng đợi về `Ready=0`.

![PT2b — Notification.Api nhận lại kết quả](anh/PT2b.png)

### PT3 — Routing key sai

Giữ API và Notification chạy. Dừng worker bằng **Ctrl+C**, chạy `pt3` ở terminal
worker và client ở terminal khác:

```powershell
# Terminal worker
$env:Grading__RoutingKey = "submission.grade"
try {
    dotnet run --no-build --project .\EventDrivenNotificationSystem\src\Grading.Worker
} finally {
    Remove-Item Env:Grading__RoutingKey -ErrorAction SilentlyContinue
}
# Terminal client
dotnet run --no-build --project .\EventDrivenNotificationSystem\src\Submission.RealtimeClient
```

Biến môi trường `Grading__RoutingKey=submission.grade` đặt routing key cho tiến trình worker.
Worker chấm bài `68214` nhưng client hết thời gian chờ sau 15 giây.

![PT3 — Client timeout khi worker phát sai routing key](anh/PT3.png)

Kết thúc ca thử: **Ctrl+C** worker sai, chạy lại `dotnet run --no-build --project .\EventDrivenNotificationSystem\src\Grading.Worker`.

### PT4 — Bật và tắt chống trùng

Giữ subscriber `order` chạy, phát sự kiện ở terminal publisher:

```powershell
dotnet run --no-build --project .\PubSubDemo\src\EventPublisher -- dup
```

Subscriber nhận một lần và bỏ qua bản trùng `EVT-0682-712ad7`.

![PT4a — Bật chống trùng](anh/PT4a.png)

Dừng subscriber `order`, chạy lại với `--no-dedup`. Ở terminal publisher phát `dup`
lần nữa:

```powershell
# Terminal subscriber
dotnet run --no-build --project .\PubSubDemo\src\EventSubscriber -- "order.*" --no-dedup
# Terminal publisher
dotnet run --no-build --project .\PubSubDemo\src\EventPublisher -- dup
```

Tham số `--no-dedup` tắt chống trùng; subscriber nhận hai lần cùng mã
`EVT-0682-66a01f`.

![PT4b — Tắt chống trùng](anh/PT4b.png)

Kết thúc ca thử: **Ctrl+C** subscriber, chạy lại `dotnet run --no-build --project .\PubSubDemo\src\EventSubscriber -- "order.*"`.

## 7. Phần mở rộng

Giữ API, Notification và worker chạy. Mở terminal Analytics, đợi xử lý hết các
sự kiện đang chờ rồi nộp một bài mới bằng client hoặc ca 3:

```powershell
dotnet run --no-build --project .\EventDrivenNotificationSystem\src\Analytics.Worker
```

Analytics nhận cả `submission.received` và `submission.graded` của bài `68215`.
Thống kê lúc chụp là 15 bài nhận, 14 bài chấm.

![B7 — Analytics nhận và thống kê sự kiện](anh/B7.png)

Notification.Api ghi từng sự kiện nhận được thành một dòng trong
`notifications.jsonl`, cạnh file thực thi. Xem nhật ký sau khi có bài được chấm:

```powershell
Get-Content .\EventDrivenNotificationSystem\src\Notification.Api\bin\Debug\net10.0\notifications.jsonl -Tail 5
```

## 8. Kết quả kiểm thử tích hợp

Lần kiểm thử ngày **23/12/2026**, dùng SDK **10.0.403**:

- Build: **0 warning, 0 error**.
- Kiểm thử tích hợp: **40/40 kiểm tra đạt**.
- Đã kiểm tra số sự kiện nhận, chống trùng, v2, các ca HTTP, SignalR,
  nhận lại sự kiện chờ và timeout khi routing key sai.

## 9. Nhật ký thực hành

| Thời điểm ngày 23/12/2026 | Nội dung | Kết quả |
|---|---|---|
| 08:35–08:49 | Bật RabbitMQ, chạy PubSubDemo, xem bindings | Đúng MSSV; subscriber nhận 3/2/5 |
| 09:19–09:25 | Chạy hệ thống nộp bài và REST Client | Bài 68201 nhận SignalR; bài 68202 GET được Graded |
| 09:29–09:31 | Dừng rồi bật lại Notification.Api | Hai bài 68212/68213 chờ và được nhận lại |
| 09:33 | Chạy worker với routing key sai | Bài 68214 được chấm, client timeout |
| 09:36 | Chạy Analytics, nộp bài mới | Nhận hai loại sự kiện của bài 68215 |
| 09:40–09:43 | Thử routing key ba cấp và chống trùng | Lưu ảnh PT1, PT4a và PT4b |
| 09:45 | Chạy lại PubSubDemo bản cuối | Lưu B2 với order.shipped, đủ 3/2/5 sự kiện |
