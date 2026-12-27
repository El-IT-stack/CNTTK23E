---
title: "Tiêu chí chấm Bài 7 – Event-driven và pub/sub"
subtitle: "Lập trình ứng dụng phân tán · Lớp CNTT K23E · Ảnh từng bước, phá thử có ảnh, chống sao chép"
author: "TS. Dương Thu Mây"
lang: vi-VN
---

# Tóm tắt một trang

Bài 7 dùng **thang chung 10 điểm** như Bài 1–6. Điểm mới: tiêu chí **Chạy được** chấm bằng **6 ảnh chụp từng bước** trên máy của em, và code có **MSSV của em** nên kết quả mỗi bạn khác nhau.

| # | Tiêu chí | Điểm | Căn cứ |
|---------|---------------|---------|------------------------------------------------------------|
| 1 | Chạy được | 4 | 6 ảnh bước `B1`–`B6` hợp lệ × 0,5 (= 3) + code đủ thành phần và **MSSV đúng** (1) |
| 2 | Phá thử có ảnh | 2 | 4 ca `PT1`–`PT4` × 0,5: dự đoán (ghi trước) + kết quả thật + giải thích + **ảnh** |
| 3 | Giải thích | 2 | 3 câu trong `README.md`, dùng **số liệu, mã bài nộp của chính em** |
| 4 | `requests.http` | 1 | ≥ 8 ca, có 200, 202, 400, 404; mỗi ca có dòng `# Mong đợi: ...` |
| 5 | Git & PR | 1 | ≥ 8 commit theo bước, không `bin/obj`, PR đúng tên, chỉ sửa thư mục của mình |

**Điểm cộng** (tối đa 0,5): BT1 `Analytics.Worker` có ảnh `B7.png`, hoặc BT3/BT4 làm đúng.
**Hạn nộp (lớp CNTT K23E):** đến **11h25 ngày 23/12/2026**. **Không nộp đúng hạn: 0 điểm.**

> **Ba điều bắt buộc trước khi chụp ảnh đầu tiên**
>
> 1. Sửa `Mssv` trong **cả hai** tệp `StudentInfo.cs` (PubSubDemo và EventDrivenNotificationSystem) thành MSSV của em.
> 2. Chạy RabbitMQ với `--hostname rmq-<MSSV>`.
> 3. Làm bài trong thư mục có MSSV (`...\Họ tên - dtcMSSV\Bai7\...`) để dấu nhắc PowerShell hiện MSSV.
>
> Ảnh không có dấu hiệu MSSV của em → **không được tính**. Code để MSSV mẫu `dtcmau000457` hoặc MSSV của bạn khác → tiêu chí 1 **tối đa 1 điểm**.

# 1. Chuẩn bị (sinh viên làm trước khi chụp)

## 1.1 Đổi MSSV trong code

```csharp
// PubSubDemo/src/EventContracts/StudentInfo.cs
// EventDrivenNotificationSystem/src/EduSubmit.Contracts/StudentInfo.cs
public const string Mssv = "dtc245200123";   // MSSV của em, chữ thường
```

Từ MSSV, chương trình tự sinh ra:

| Ở đâu | Ví dụ với MSSV `dtc245200123` |
|----------------------------------------|------------------------------------------------------------|
| Mã bài nộp (4 số cuối × 100 + 1, 2, 3…) | `12301`, `12302`, … |
| Mã sự kiện PubSubDemo | `EVT-0123-a1b2c3` (6 ký tự ngẫu nhiên mỗi lần chạy) |
| Đầu mỗi dòng in ra | `[dtc245200123] ...` |
| Tên kết nối trên trang quản trị RabbitMQ | `Grading.Worker-dtc245200123`, `Notification.Api-dtc245200123`, `EventPublisher-dtc245200123` |
| `GET http://localhost:5300/` | `{"service":"Notification.Api","student":"dtc245200123",...}` |

## 1.2 Chạy RabbitMQ mang MSSV

```powershell
docker rm -f edusubmit-rabbitmq        # nếu còn container Bài 6
docker run --name edusubmit-rabbitmq --hostname rmq-dtc245200123 --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management
```

Trang quản trị `http://localhost:15672` (guest / guest): góc phải trên hiện **`rabbit@rmq-dtc245200123`**.

# 2. Ảnh bắt buộc

## 2.1 Quy tắc chung (giống Bài 1–6)

| # | Quy tắc | Nếu sai |
|---------|------------------------------------------------------------|-------------------------------------------------|
| 1 | Ảnh đặt trong `Bai7/anh/`, tên đúng như bảng dưới (`B1.png`, `PT2a.png`…), PNG/JPG ≤ 1 MB | Không tìm thấy = thiếu |
| 2 | Ảnh **nhúng trong `README.md`**: `![B4](anh/B4.png)` | GV không thấy ảnh = thiếu |
| 3 | Ảnh thấy đủ **3 thứ**: ① **thao tác** (lệnh đã gõ, request, dòng code đã sửa); ② **kết quả**; ③ **dấu hiệu chính chủ** (xem 2.4) | Thiếu ① hoặc ② → một nửa; thiếu ③ → 0 |
| 4 | Chụp **cả cửa sổ hoặc cả màn hình** bằng Win + Shift + S, **thấy đồng hồ** trên thanh tác vụ. Không chụp bằng điện thoại | Chữ không đọc được = thiếu |
| 5 | Kết quả ghi trong bảng phải **khớp** với ảnh | Không khớp → 0 |
| 6 | Không dùng ảnh của bạn khác, ảnh trong slide hay tài liệu của giảng viên | 0 tiêu chí liên quan cho **mọi** bài có ảnh trùng |

## 2.2 Sáu ảnh từng bước (tiêu chí 1 – mỗi ảnh 0,5)

| Ảnh | Bước trong slide | Phải thấy trong ảnh | Dấu hiệu chính chủ |
|---------|---------------------|------------------------------------------------------------|------------------------------------|
| `B1.png` | Bước 0 – bật RabbitMQ | PowerShell đã chạy `docker run ... --hostname rmq-<MSSV>` + trình duyệt trang **Overview** | `rabbit@rmq-<MSSV>` ở góc phải |
| `B2.png` | PubSubDemo chạy | **4 cửa sổ** trên một màn hình: publisher + subscriber `order.*`, `user.*`, `#`; `order.*` nhận 3, `user.*` nhận 2, `#` nhận 5 | `EVT-<4 số cuối MSSV>-…`, `[MSSV]` |
| `B3.png` | Trang quản trị | Tab **Exchanges** → `demo.events` → bảng **Bindings** 3 dòng | `rabbit@rmq-<MSSV>` |
| `B4.png` | EduSubmit 7.3 chạy | **4 cửa sổ**: Submission.Api, Notification.Api, Grading.Worker, client in `SignalR: submission ... da cham xong, score=...` | Mã bài nộp `<4 số cuối>01`, `[MSSV]` |
| `B5.png` | Trang quản trị | Tab **Connections** có `Grading.Worker-<MSSV>`, `Notification.Api-<MSSV>` | Tên kết nối + `rabbit@rmq-<MSSV>` |
| `B6.png` | `requests.http` | VS Code: tệp `requests.http` bên trái, phản hồi **ca 5** (`200`, `"status":"Graded"`) bên phải | Mã bài nộp theo MSSV |

Ảnh cộng điểm: `B7.png` – `Analytics.Worker` (BT1) in đủ `submission.received` và `submission.graded` với mã bài nộp theo MSSV.

## 2.3 Bốn ca phá thử bắt buộc (tiêu chí 2 – mỗi ca 0,5)

| # | Thao tác | Kết quả cần thấy trong ảnh |
|---------|------------------------------------------------------------|------------------------------------------------------------|
| PT1 | PubSubDemo: chạy thêm subscriber `order.#`, rồi `dotnet run --project src/EventPublisher -- order.created.v2` | Một ảnh có 3 cửa sổ: publisher; `order.*` **không** nhận; `order.#` **nhận** |
| PT2 | Tắt Notification.Api (Ctrl+C), nộp 2 bài, rồi chạy lại Notification.Api | `PT2a.png`: tab **Queues**, hàng đợi `edusubmit.notifications.submission-graded` **Ready 2, Consumers 0** + cửa sổ worker đã chấm. `PT2b.png`: Notification.Api vừa bật lại in 2 dòng `Nhan event submission.graded` |
| PT3 | Sửa **tạm** ở Grading.Worker: `routingKey: "submission.grade"` (thiếu chữ d), chạy client | Dòng code đã sửa + worker vẫn in `Da phat event` (**không lỗi**) + client `Qua thoi gian cho thong bao SubmissionGraded.` Chụp xong **sửa lại** |
| PT4 | PubSubDemo: `dotnet run --project src/EventPublisher -- dup`, rồi comment khối `if (!processedIds.TryAdd(...))` và chạy `dup` lần nữa | `PT4a.png`: `Bo qua trung lap: EVT-<4 số>-…`. `PT4b.png`: cùng một EventId được `Nhan` **hai lần** |

**Ca tự chọn** (thay cho một ca bắt buộc bị 0, hoặc để học thêm): phát 3 sự kiện **trước** khi bật subscriber → subscriber nhận 0; chạy hai cửa sổ cùng mẫu `order.*` → `405 RESOURCE_LOCKED`; tắt RabbitMQ → Notification.Api `BackgroundService failed … BrokerUnreachableException`, Submission.Api trả 500.

**Cách tính một ca:**

| Ca phá thử có… | Điểm |
|------------------------------------------------------------|---------|
| Dự đoán, kết quả thật, giải thích đúng **và** ảnh hợp lệ | 0,5 |
| Ảnh hợp lệ nhưng thiếu dự đoán hoặc giải thích sai | 0,25 |
| Ảnh thiếu ① thao tác hoặc ② kết quả | 0,25 |
| **Không có ảnh**, ảnh không đọc được, không khớp bảng, hoặc không có dấu hiệu MSSV | **0** |

## 2.4 Dấu hiệu chính chủ – mỗi ảnh có ít nhất **một**

- `rabbit@rmq-<MSSV>` ở góc phải trang quản trị RabbitMQ;
- tiền tố `[<MSSV>]` ở đầu dòng log, hoặc mã bài nộp/mã sự kiện mang **4 số cuối MSSV**;
- tên kết nối `...-<MSSV>` ở tab Connections;
- dấu nhắc PowerShell có thư mục mang MSSV.

**Ảnh nào có mã `457xx`, `EVT-0457-…` hoặc `dtcmau000457` là ảnh của MSSV mẫu – không được tính.**

# 3. Chống sao chép

Code mẫu giống nhau là bình thường. Cái được chấm là **kết quả chạy trên máy của em**. Sáu lớp kiểm tra:

| # | Lớp | Cách hoạt động | Hậu quả khi phát hiện |
|---------|------------------------|------------------------------------------------------------|------------------------------------------------------------|
| 1 | MSSV trong code | Máy đọc `Mssv` trong mọi `StudentInfo.cs`, so với MSSV ở tên thư mục | Khác hoặc thiếu → tiêu chí 1 tối đa 1, cảnh báo đỏ |
| 2 | MSSV trong broker và log | Mã bài nộp, mã sự kiện, tên node, tên kết nối đều suy ra từ MSSV | Ảnh lộ MSSV khác → ảnh đó 0 |
| 3 | Đường dẫn + đồng hồ | Dấu nhắc có thư mục MSSV; giờ trên ảnh phải hợp lý so với giờ commit | Giờ ảnh sau giờ commit chứa ảnh, hoặc lệch bất thường → GV hỏi lại |
| 4 | So trùng ảnh tự động | `bang_theo_doi.py` so **từng byte** mọi ảnh của cả lớp (ảnh bước và ảnh phá thử) | Trùng → cả hai bài: tiêu chí liên quan gợi ý 0, cảnh báo đỏ; GV xác định người chụp thật (commit sớm hơn, đường dẫn có MSSV) |
| 5 | Commit theo bước | Ảnh commit cùng bước làm ra nó, các commit rải theo thời gian | Một commit chứa toàn bộ bài sát hạn → Git 0,25 và GV kiểm tra kỹ |
| 6 | Vấn đáp 3 phút (đề xuất) | Mỗi buổi GV gọi ngẫu nhiên vài bạn mở máy chạy lại một ca PT | Không làm lại được → tiêu chí 2 = 0, xem xét cả bài |

Câu giải thích (tiêu chí 3) phải dẫn **mã bài nộp, giờ, số liệu của em**. Câu trả lời giống hệt bạn khác, hoặc dẫn số không khớp với ảnh của em → câu đó 0.

# 4. Ba câu giải thích (tiêu chí 3)

1. Sự kiện khác yêu cầu thế nào? Vì sao `Grading.Worker` **không gọi** `Notification.Api` bằng HTTP? Vẽ luồng của em với **mã bài nộp thật** (client → API → hàng đợi → worker → exchange → hàng đợi thông báo → Notification.Api → SignalR → client).
2. Vì sao **mỗi subscriber một hàng đợi riêng**? So sánh với Bài 6 (nhiều worker chung hàng đợi chia việc). Dẫn kết quả `B2` (3/2/5) và `PT1`.
3. Vì sao worker **phát sự kiện trước, ack job sau**? RabbitMQ giao "ít nhất một lần" thì subscriber phải làm gì? Dẫn `PT4`.

Mỗi câu đủ ý **2/3 điểm**, đúng một phần **1/3**, làm tròn 0,25.

# 5. `requests.http` (tiêu chí 4)

Tối thiểu 8 ca, mỗi ca có dòng `# Mong đợi:` phía trên:

| # | Request | Mong đợi |
|---------|------------------------------------------------------------|--------------------------------------------|
| 1 | `GET http://localhost:5200/` | 200 |
| 2 | `GET http://localhost:5300/` | 200, có `"student":"<MSSV>"` |
| 3 | `POST http://localhost:5200/api/submissions` | 202 `Processing` |
| 4 | `GET http://localhost:5200/api/submissions/<mã>` | 200 `Processing` (kết quả không quay về API) |
| 5 | `GET http://localhost:5300/api/submissions/<mã>/notifications` | 200 `Graded` + điểm |
| 6 | `GET http://localhost:5300/api/submissions/99999/notifications` | 404 |
| 7 | `GET http://localhost:5200/api/submissions/99999` | 404 |
| 8 | `POST` JSON hỏng | 400 |

Đủ 8 ca và đủ mã → 1; có tệp nhưng thiếu → 0,5; không có → 0.

# 6. Git & PR (tiêu chí 5)

| Phần | Điểm | Đạt khi |
|----------------|---------|------------------------------------------------------------|
| Commit theo bước | 0,5 | ≥ 8 commit, ví dụ: `Bai7 - B0: doi MSSV`, `B1: contract`, `B2: publisher`, `B3: subscriber`, `B4: worker phat su kien`, `B5: Notification.Api`, `B6: client`, `PT: anh pha thu`. Từ 2 đến 7 commit → 0,25 |
| Sạch và đúng chỗ | 0,5 | Không `bin/`, `obj/`, `.vs/`; ảnh ≤ 1 MB; PR tên `Bai7 - MSSV - Họ tên`; chỉ sửa thư mục của mình. Sai một điều → 0,25; từ hai → 0 |

# 7. Cấu trúc nộp

```text
Họ tên - dtcMSSV/
└── Bai7/
    ├── PubSubDemo/                       (StudentInfo.Mssv = MSSV của em)
    │   ├── PubSubDemo.slnx
    │   └── src/EventContracts, EventPublisher, EventSubscriber
    ├── EventDrivenNotificationSystem/    (StudentInfo.Mssv = MSSV của em)
    │   ├── EventDrivenNotificationSystem.slnx
    │   ├── src/EduSubmit.Contracts, Submission.Api, Grading.Worker,
    │   │       Notification.Api, Submission.RealtimeClient
    │   └── requests.http
    ├── README.md                         (bảng ảnh bước + bảng phá thử + 3 câu)
    └── anh/
        ├── B1.png … B6.png  (B7.png nếu làm BT1)
        ├── PT1.png  PT2a.png  PT2b.png  PT3.png  PT4a.png  PT4b.png
        └── CD1.png          (ảnh chạy đúng, để phúc khảo)
```

Không nộp `bin/`, `obj/`.
