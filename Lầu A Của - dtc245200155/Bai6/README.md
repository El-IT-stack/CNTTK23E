# Bài 6 – Xử lý bất đồng bộ với hàng đợi (RabbitMQ) và Worker Service

- **Họ và tên:** Lầu A Của
- **MSSV:** `dtc245200155`
- **Lớp:** CNTT K23E
- **Thư mục nộp bài:** `Lầu A Của - dtc245200155/Bai6/`
- **Mã commit ngắn chạy kiểm thử (`git rev-parse --short HEAD`):** `398462af`
- **Môi trường:** Windows PowerShell · .NET SDK `10.0.402` · Docker `29.9.1` · RabbitMQ `3.13.7` (`rabbitmq:3-management`) · `RabbitMQ.Client` `7.2.2`

---

## 1. Cấu trúc thư mục (đủ 4 project bắt buộc + bài nâng cao)

```text
Lầu A Của - dtc245200155/Bai6/
├── .gitignore                                  # Loại trừ bin/, obj/, .vs/
├── nuget.config
├── README.md                                   # Báo cáo, 3 câu giải thích & bảng phá thử
├── anh/                                        # Ảnh minh chứng (PNG <= 1 MB)
│   ├── CD1.png
│   ├── CD2.png
│   ├── PT1.png
│   ├── PT2.png
│   ├── PT3a.png
│   ├── PT3b.png
│   ├── PT4a.png
│   └── PT4b.png
├── RabbitMqDemo/                               # Solution 1: Demo cơ bản RabbitMQ
│   ├── RabbitMqDemo.slnx
│   └── src/
│       ├── MessageSender/                      # Project 1: Producer gửi vào queue demo.tasks
│       └── TaskProcessor/                      # Project 2: Consumer nhận, xử lý & ACK
└── AsyncQueueSubmissionSystem/                 # Solution 2: EduSubmit bất đồng bộ
    ├── AsyncQueueSubmissionSystem.slnx
    ├── requests.http                           # 9 ca kiểm thử (mỗi ca có # Mong đợi: ...)
    └── src/
        ├── EduSubmit.Contracts/                # Hợp đồng dùng chung (kèm Priority = 1 theo BT1)
        ├── Submission.Api/                     # Project 3: Web API Producer (202 Accepted)
        ├── Grading.Worker/                     # Project 4: Consumer chấm bài nền (autoAck=false, prefetch=1)
        └── Notification.Worker/                # Nâng cao BT4: Competing Consumers
```

---

## 2. Giải thích 3 câu hỏi cốt lõi

### Câu 1. Vì sao nên dùng hàng đợi RabbitMQ để chấm bài bất đồng bộ thay vì xử lý đồng bộ ngay trong `Submission.Api`?
- Ở chế độ **đồng bộ** (`POST /api/submissions/sync-demo`), request HTTP bị giữ suốt toàn bộ thời gian chấm bài (**~2025 ms** cho mỗi bài). Khi hàng chục/hàng trăm sinh viên nộp bài cùng lúc, luồng xử lý HTTP bị cạn kiệt, gây timeout hoặc sập API.
- Khi tách bằng **RabbitMQ**, `Submission.Api` chỉ làm nhiệm vụ tiếp nhận, đóng gói `GradingJobMessage`, đẩy vào hàng đợi bền vững (`edusubmit.grading.jobs`, `durable = true`, `persistent = true`) và trả ngay **`HTTP 202 Accepted`** trong **< 10 ms** kèm `submissionId` và `statusUrl`. Công việc nặng (chấm bài ~2 giây) do `Grading.Worker` xử lý ở tiến trình nền, dễ dàng mở rộng ngang bằng cách bật thêm nhiều Worker (W1, W2, W3).

### Câu 2. Phân biệt `Ready` và `Unacked`; vai trò của `autoAck = false`, `BasicAckAsync`, `BasicNackAsync` và `prefetch = 1`?
- **`Ready`**: Thông điệp đang chờ trong hàng đợi, **chưa được giao** cho Consumer nào (ví dụ khi tất cả Worker đều tắt như ở PT4a).
- **`Unacked` (Unacknowledged)**: Thông điệp **đã giao** cho một Worker đang xử lý nhưng Worker **chưa gửi ACK** xác nhận (ví dụ đang chấm giữa chừng ở PT3a hoặc gặp lỗi không ACK ở PT1).
- **`autoAck = false` & `BasicAckAsync`**: RabbitMQ chỉ xóa thông điệp khỏi hàng đợi **sau khi** Worker xử lý xong và chủ động gọi `BasicAckAsync`. Nhờ đó nếu Worker tắt đột ngột trước khi xong, thông điệp không bị mất.
- **`BasicNackAsync`**:
  - `requeue = true`: dùng cho lỗi tạm thời (mạng/dịch vụ chấm tạm bận) để RabbitMQ đưa lại vào hàng đợi thử lại.
  - `requeue = false`: dùng cho thông điệp hỏng không thể phục hồi (JSON sai cú pháp) để tránh vòng lặp vô hạn (*poison message loop*).
- **`prefetch = 1` (`BasicQosAsync(0, 1, false)`)**: Mỗi Worker chỉ nhận tối đa 1 thông điệp chưa ACK tại một thời điểm, giúp chia tải công bằng (*Fair Dispatch*) giữa nhiều Worker.

### Câu 3. Sự khác nhau khi tắt `Grading.Worker` so với tắt RabbitMQ Broker? Khi Worker tắt giữa chừng lúc đang chấm thì điều gì xảy ra?
- **Tắt `Grading.Worker` (PT4):** `Submission.Api` vẫn hoạt động bình thường, vẫn nhận bài và trả **`202 Accepted`**; thông điệp được lưu an toàn trên hàng đợi (`Ready = 3`). Khi bật lại Worker, toàn bộ 3 bài tiếp tục được chấm hết (`Ready = 0`).
- **Tắt RabbitMQ Broker (PT2):** Mất thành phần trung chuyển tin nhắn nên `Submission.Api` không thể publish được và phát sinh **`HTTP 500 BrokerUnreachableException`**. Vì vậy trong thực tế, Broker là hạ tầng lõi cần chạy dự phòng (cluster / HA).
- **Tắt `Grading.Worker` giữa lúc đang chấm (PT3):** Vì `autoAck = false` và Worker chưa gọi `BasicAckAsync`, ngay khi kết nối TCP của Worker bị ngắt, RabbitMQ lập tức thu hồi thông điệp từ **`Unacked = 1`** trả về **`Ready = 1`** và giao lại cho Worker khác với cờ `Redelivered = true` (in `[GIAO LAI]`), đảm bảo **không mất bài nộp**.

---

## 3. Minh chứng chạy đúng (`CD1`, `CD2`)

| Mã | Nội dung kiểm chứng | Kết quả thực tế | Ảnh minh chứng |
|---|---|---|---|
| **CD1** | Chạy đủ 4 project: `MessageSender` gửi 3 tác vụ & `TaskProcessor` xử lý ACK trên queue `demo.tasks`; `Submission.Api` nhận bài (`dtc245200155`, `Priority = 3`) trả `202 Accepted`, `Grading.Worker W1` chấm `7.4/10` và ACK, `GET /api/submissions/3fbd1926-6ff3-4948-b2d3-0d0de886b941` chuyển từ `Processing` → `Graded` | Đạt 100% cả 4 project | ![CD1](anh/CD1.png) |
| **CD2** | Kiểm tra RabbitMQ Management (`http://localhost:15672/#/queues`): hàng đợi `edusubmit.grading.jobs` (`Durable`), `Ready = 0`, `Unacked = 0`; so sánh `sync-demo` (`2025ms`) vs `202 Accepted`; kiểm thử `requests.http` (`Priority = 9` → `400`, ID không tồn tại → `404`); 3 Worker chia đều 10 bài (`W1 = 3, W2 = 4, W3 = 3`) | Đạt 100%, 0 bài trùng lặp | ![CD2](anh/CD2.png) |

---

## 4. Bảng 4 ca phá thử (`PT1` – `PT4`)

| Ca | Thao tác phá thử | Dự đoán trước khi chạy | Kết quả thực tế (khớp ảnh) | Giải thích | Ảnh |
|---|---|---|---|---|---|
| **PT1** | Gửi `POST /api/submissions` **thiếu `answerText`** (`studentId: "dtc245200155"`, `assignmentId: "BAI6-PT1"`, `priority: 1`) | API vẫn tiếp nhận trả `202`; Worker nhận thấy thiếu `answerText` nên báo lỗi, không ACK → `Unacked = 1` | API trả **`HTTP 202 Accepted`** (`id = a5170d7e-1364-45d9-9a97-4566eb79c7cc`); `W1` in `[LOI - PT1] Bai nop ... thieu answerText! KHONG gui ACK`; RabbitMQ hiển thị **`Ready = 0, Unacked = 1`** | API không kiểm tra nội dung `answerText` mà đẩy thẳng vào queue; Worker phát hiện lỗi nghiệp vụ và không gọi `BasicAckAsync` nên RabbitMQ giữ tin ở trạng thái `Unacked = 1` cho đến khi Worker đóng kết nối hoặc NACK. | ![PT1](anh/PT1.png) |
| **PT2** | Dừng container RabbitMQ (`docker stop edusubmit-rabbitmq`), sau đó gửi `POST /api/submissions` | API không kết nối được Broker nên trả lỗi **`500 BrokerUnreachableException`** | API trả **`HTTP 500 Internal Server Error`** kèm JSON `{"error": "BrokerUnreachableException", "status": 500, "detail": "None of the specified endpoints were reachable"}` | Producer phụ thuộc trực tiếp vào Broker để ghi nhận công việc; khi RabbitMQ tắt thì bước `CreateConnectionAsync` / `BasicPublishAsync` ném `BrokerUnreachableException`. | ![PT2](anh/PT2.png) |
| **PT3a** | Bật `Grading.Worker W1`, gửi bài `44ad4407-1f95-44f3-b3d4-7387cdc96bb8`, đợi ~1s lúc `W1` đang chấm (`Unacked = 1`) rồi **tắt đột ngột `W1`** trước khi ACK | RabbitMQ chuyển thông điệp từ `Unacked = 1` về `Ready = 1` | Đang chấm: **`Ready = 0, Unacked = 1`**; ngay sau khi kill `W1`: **`Ready = 1, Unacked = 0, Consumers = 0`** | Do đặt `autoAck = false`, khi kênh của `W1` bị ngắt đột ngột mà chưa gửi ACK, RabbitMQ tự động thu hồi và đưa tin trở lại hàng đợi (`Ready = 1`). | ![PT3a](anh/PT3a.png) |
| **PT3b** | Bật Worker khác (**`W2`**) để nhận lại bài vừa thu hồi từ `PT3a` | `W2` nhận lại đúng bài `44ad4407-...` với cờ giao lại (`GIAO LAI`), chấm xong và ACK → `Ready = 0` | `W2` in **`[GIAO LAI] Nhan bai nop 44ad4407-1f95-44f3-b3d4-7387cdc96bb8 \| Redelivered: True`**, chấm xong **`9.2/10`** (`2003ms`) và `[ACK]`; queue về **`Ready = 0, Unacked = 0`** | RabbitMQ đánh dấu `Redelivered = true` cho thông điệp được giao lại; Worker mới xử lý trọn vẹn và gửi ACK giúp không mất dữ liệu. | ![PT3b](anh/PT3b.png) |
| **PT4a** | **Tắt toàn bộ Worker**, gửi liên tiếp **3 bài nộp** (`dtc245200155_B1`..`B3`) qua `POST /api/submissions` | Cả 3 request trả `202 Accepted`; RabbitMQ giữ nguyên **`Ready = 3, Unacked = 0`** | Cả 3 request trả **`HTTP 202 Accepted`** (`62f5d767...`, `f00590e2...`, `8d3aebe7...`); RabbitMQ hiển thị **`Ready = 3, Unacked = 0, Consumers = 0, Durable = True`** | Hàng đợi đóng vai trò bộ đệm tách rời API và Worker; khi Worker tắt, API vẫn nhận bài bình thường và lưu an toàn trong hàng đợi durable. | ![PT4a](anh/PT4a.png) |
| **PT4b** | **Bật lại `Grading.Worker W1`** sau bước `PT4a` | `W1` lần lượt chấm hết cả 3 bài và ACK; RabbitMQ về **`Ready = 0, Unacked = 0`** | `W1` nhận và chấm đủ 3 bài (`62f5d767...`, `f00590e2...`, `8d3aebe7...`), gửi `[ACK]` từng bài; RabbitMQ trở về **`Ready = 0, Unacked = 0`** | Ngay khi Consumer kết nối lại, RabbitMQ tuần tự giao các thông điệp đang chờ để hệ thống tự phục hồi xử lý. | ![PT4b](anh/PT4b.png) |

---

## 5. Bài tập nâng cao (BT1, BT2, BT4)

### 5.1. BT1 – Trường `Priority`
- Thêm `int Priority = 1` vào `SubmitAssignmentRequest` và `GradingJobMessage` trong `EduSubmit.Contracts`.
- Hợp lệ trong khoảng `1..3`: `Priority = 3` → `202 Accepted` và `Grading.Worker` in rõ `Priority: 3`; `Priority = 9` → `400 Bad Request`.
- *Lưu ý:* `Priority` chỉ được truyền và in ra theo giáo trình, chưa cấu hình `x-max-priority` nên RabbitMQ vẫn giao theo FIFO.

### 5.2. BT2 – Bảng phân chia 10 bài cho 3 Worker (`W1`, `W2`, `W3`, khớp ảnh `CD2.png`)

| STT | Sinh viên | Priority | SubmissionId | Worker xử lý | Điểm | Trạng thái |
|:---:|---|:---:|---|:---:|:---:|:---:|
| 1 | `SV01` | 1 | `501c59ec-0906-4e22-9084-3c7ca58df4db` | **W2** | 7.0 | ACK |
| 2 | `SV02` | 2 | `6c19a381-9448-44c6-b581-81e37d29604f` | **W3** | 7.0 | ACK |
| 3 | `SV03` | 3 | `da002323-bcb2-4ca0-bbfa-4afa58443f4c` | **W1** | 7.0 | ACK |
| 4 | `SV04` | 1 | `89d4fb98-ea57-4376-99a4-a57d599f68b6` | **W2** | 7.0 | ACK |
| 5 | `SV05` | 2 | `1529fc7e-23e3-4ab6-811e-099fd848031b` | **W1** | 7.0 | ACK |
| 6 | `SV06` | 3 | `06cafb31-9063-43c3-9786-0468690918d8` | **W3** | 7.0 | ACK |
| 7 | `SV07` | 1 | `4551573c-6042-4a35-b8ee-2019cfa50d20` | **W2** | 7.0 | ACK |
| 8 | `SV08` | 2 | `507e04ac-1fd1-4393-9b6d-07c2d95ffd43` | **W3** | 7.0 | ACK |
| 9 | `SV09` | 3 | `3781fbae-89ba-4e27-89c8-97f993665086` | **W1** | 7.0 | ACK |
| 10 | `SV10` | 1 | `b59b0a3b-63a0-4019-88e9-7f59eade61d4` | **W2** | 7.0 | ACK |

- **Tổng kết phân tải:** `W1 = 3 bài`, `W2 = 4 bài`, `W3 = 3 bài` (tổng 10/10 bài, 0 trùng lặp).

### 5.3. BT4 – `Notification.Worker` (Competing Consumers & đề xuất Fanout Exchange)
- Khi chạy song song `Grading.Worker` và `Notification.Worker` cùng lắng nghe một hàng đợi `edusubmit.grading.jobs`, mỗi thông điệp chỉ giao cho **1 trong 2** tiến trình (**Competing Consumers**), dẫn đến thông báo lấy mất tin của bộ chấm bài.
- **Giải pháp:** Dùng **`fanout` exchange** phát cùng một sự kiện tới 2 hàng đợi riêng (`edusubmit.grading.jobs` và `edusubmit.notifications`) để cả hai nhóm Worker độc lập đều nhận đủ thông điệp.

---

## 6. Hướng dẫn chạy nhanh & kiểm thử `requests.http`

1. **Cửa sổ 1 – RabbitMQ:**
   ```powershell
   docker run --name edusubmit-rabbitmq --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management
   ```
2. **Chạy `RabbitMqDemo` (Project 1 & 2):**
   ```powershell
   cd "D:\CNTTK23E\Lầu A Của - dtc245200155\Bai6\RabbitMqDemo"
   dotnet run --project src/TaskProcessor -- TaskProcessor-1
   dotnet run --project src/MessageSender -- 3
   ```
3. **Chạy `AsyncQueueSubmissionSystem` (Project 3 & 4 – 5 cửa sổ PowerShell):**
   ```powershell
   cd "D:\CNTTK23E\Lầu A Của - dtc245200155\Bai6\AsyncQueueSubmissionSystem"
   dotnet run --project src/Submission.Api --urls http://localhost:5060
   dotnet run --project src/Grading.Worker -- W1
   dotnet run --project src/Grading.Worker -- W2
   dotnet run --project src/Grading.Worker -- W3
   ```
4. **Kiểm thử API:** Mở [`AsyncQueueSubmissionSystem/requests.http`](AsyncQueueSubmissionSystem/requests.http) (9 ca, mỗi ca đều có dòng `# Mong đợi: ...`) và bấm **Send Request** trong VS Code REST Client.
