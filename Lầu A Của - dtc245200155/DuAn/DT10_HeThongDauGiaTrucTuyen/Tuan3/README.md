# Bài 3: Giao tiếp thời gian thực với SignalR (Tuần 3)

## 1. Thông tin bài tập

- **Sinh viên thực hiện:** Lầu A Của
- **Mã sinh viên:** DTC245200155
- **Lớp:** CNTTK23E
- **Học phần:** Phát triển ứng dụng phân tán
- **Đề tài nhóm/cá nhân:** DT10 – Hệ thống đấu giá trực tuyến (`DT10_HeThongDauGiaTrucTuyen`)
- **Nội dung thực hành:** Bài 3 – Giao tiếp thời gian thực với SignalR (gồm 2 hệ thống: `PingSignalR` và `RealtimeSubmissionSystem`)
- **Nhánh Git thực hiện:** `duan-tuan3-dtc245200155`

---

## 2. Mục tiêu Bài 3

1. Hiểu mô hình kết nối hai chiều (full-duplex) giữa Client và Server bằng **SignalR**, phân biệt khi nào dùng **REST** (khởi tạo hành động, truy vấn trạng thái chuẩn) và khi nào dùng **SignalR** (đẩy thông báo trạng thái tức thì từ Server về Client).
2. Thực hành đầy đủ các cơ chế gửi thông điệp trong `Hub`: `Clients.Caller` (`Echo`), `Clients.All` (`Broadcast`), `Groups.AddToGroupAsync` / `Clients.Group` (`JoinGroup`, `SendToGroup`, `WatchSubmission`), và các hook vòng đời `OnConnectedAsync` / `OnDisconnectedAsync`.
3. Sử dụng `IHubContext<THub>` để đẩy sự kiện từ tác vụ xử lý nền (`SimulateGradingAsync`) bên ngoài `Hub` về đúng nhóm Client đang theo dõi lượt nộp.
4. Kiểm thử vòng đời kết nối với `WithAutomaticReconnect()` và thực hiện đầy đủ các thí nghiệm lỗi / thí nghiệm phân tán để nắm rõ hành vi mạng, sai đường dẫn Hub, sai tên sự kiện, và mất thông điệp khi đăng ký nhóm muộn.

---

## 3. Cấu trúc thư mục

```text
Tuan3/
├── Directory.Build.props
├── nuget.config
├── README.md
├── PingSignalR/
│   ├── PingSignalR.slnx
│   └── src/
│       ├── Ping.Api/
│       │   ├── Ping.Api.csproj
│       │   ├── Program.cs
│       │   └── Properties/launchSettings.json
│       └── Ping.Client/
│           ├── Ping.Client.csproj
│           └── Program.cs
└── RealtimeSubmissionSystem/
    ├── RealtimeSubmissionSystem.slnx
    ├── requests.http
    └── src/
        ├── Submission.RealtimeApi/
        │   ├── Submission.RealtimeApi.csproj
        │   ├── Program.cs
        │   └── Properties/launchSettings.json
        └── Submission.RealtimeClient/
            ├── Submission.RealtimeClient.csproj
            └── Program.cs
```

> Lưu ý: Không commit thư mục `bin/` và `obj/` lên Git.

---

## 4. Công nghệ sử dụng

- **Ngôn ngữ & Nền tảng:** C# / .NET 10
- **Máy chủ API & Hub:** ASP.NET Core Minimal API + SignalR (`AddSignalR()`, `MapHub<THub>()`)
- **Máy khách Console:** `HttpClient` + `Microsoft.AspNetCore.SignalR.Client` phiên bản `10.0.15`
- **Kiểm thử HTTP:** `curl.exe`, `requests.http`
- **Môi trường & Quản lý mã nguồn:** Windows PowerShell 5.1, Git / GitHub

---

## 5. Các lệnh tạo project

### Phần PingSignalR

```powershell
mkdir PingSignalR\src -Force
cd PingSignalR
dotnet new sln -n PingSignalR --format slnx
dotnet new web -n Ping.Api -o src/Ping.Api
dotnet new console -n Ping.Client -o src/Ping.Client
dotnet sln PingSignalR.slnx add src/Ping.Api/Ping.Api.csproj src/Ping.Client/Ping.Client.csproj
dotnet add src/Ping.Client/Ping.Client.csproj package Microsoft.AspNetCore.SignalR.Client --version 10.0.15
```

### Phần RealtimeSubmissionSystem (EduSubmit Realtime)

```powershell
mkdir RealtimeSubmissionSystem\src -Force
cd RealtimeSubmissionSystem
dotnet new sln -n RealtimeSubmissionSystem --format slnx
dotnet new web -n Submission.RealtimeApi -o src/Submission.RealtimeApi
dotnet new console -n Submission.RealtimeClient -o src/Submission.RealtimeClient
dotnet sln RealtimeSubmissionSystem.slnx add src/Submission.RealtimeApi/Submission.RealtimeApi.csproj src/Submission.RealtimeClient/Submission.RealtimeClient.csproj
dotnet add src/Submission.RealtimeClient/Submission.RealtimeClient.csproj package Microsoft.AspNetCore.SignalR.Client --version 10.0.15
```

---

## 6. Các lệnh build và chạy

### Build toàn bộ từ thư mục `Tuan3/`

```powershell
# Build PingSignalR
dotnet build PingSignalR/PingSignalR.slnx --no-restore -m:1

# Build RealtimeSubmissionSystem
dotnet build RealtimeSubmissionSystem/RealtimeSubmissionSystem.slnx --no-restore -m:1
```

---

## 7. Hướng dẫn chạy từng terminal

### A. Chạy `PingSignalR` (3 Terminal – cổng `5200`)

- **Terminal 1 (Máy chủ `Ping.Api`):**
  ```powershell
  cd PingSignalR/src/Ping.Api
  dotnet run --urls http://localhost:5200
  ```
- **Terminal 2 (Máy khách An – ở chế độ chờ nhận và kiểm tra reconnect):**
  ```powershell
  cd PingSignalR/src/Ping.Client
  dotnet run -- http://localhost:5200 An
  ```
- **Terminal 3 (Máy khách Bình – gửi Echo, Group và Broadcast):**
  ```powershell
  cd PingSignalR/src/Ping.Client
  dotnet run -- http://localhost:5200 Binh --no-wait
  ```

### B. Chạy `RealtimeSubmissionSystem` (EduSubmit Realtime – cổng `5000`)

- **Terminal 1 (Máy chủ `Submission.RealtimeApi`):**
  ```powershell
  cd RealtimeSubmissionSystem/src/Submission.RealtimeApi
  dotnet run --urls http://localhost:5000
  ```
- **Terminal 2 (Máy khách `SV001`):**
  ```powershell
  cd RealtimeSubmissionSystem/src/Submission.RealtimeClient
  dotnet run -- http://localhost:5000 SV001
  ```
- **Terminal 3 (Tuỳ chọn – chạy song song `SV002` để kiểm tra tách nhóm):**
  ```powershell
  cd RealtimeSubmissionSystem/src/Submission.RealtimeClient
  dotnet run -- http://localhost:5000 SV002
  ```

Các cờ thử nghiệm tích hợp sẵn trong client:
- `Ping.Client`: `--wrong-hub`, `--wrong-event`, `--no-wait`
- `Submission.RealtimeClient`: `--wrong-hub`, `--wrong-event`, `--late-watch`

---

## 8. Kết quả chạy thực tế `PingSignalR`

### 8.1. Kiểm tra endpoint & SignalR negotiate (`http://localhost:5200`)

- `GET /` -> HTTP `200`: `{"service":"PingApi","status":"running"}`
- `POST /hubs/ping/negotiate?negotiateVersion=1` -> HTTP `200`, trả về `connectionId: "AE7JFyj4IXpunMRDSLzazA"` và danh sách transport `WebSockets`, `ServerSentEvents`, `LongPolling`.
- `GET /hubs/ping` (không kèm `id`) -> HTTP `400`: `Connection ID required`.

### 8.2. Kiểm tra 3 terminal (Echo, Broadcast, Group) và `WithAutomaticReconnect()`

- Khi chạy `An` (`5-A2wyRU`) ở Terminal 2 và `Binh` (`VnYbaoZB`) ở Terminal 3:
  - `An` chỉ nhận `[Echo]` của chính mình, không nhận `[Echo]` của `Binh`.
  - `An` nhận `[Group]` và `[Broadcast]` do `Binh` gửi sau khi tham gia nhóm `lop-hoc-01`.
- Khi tắt máy chủ `Ping.Api` rồi khởi động lại trong lúc `An` đang chạy:
  ```text
  [Lifecycle] Dang ket noi lai...
  [Lifecycle] Da ket noi lai: inay4_zZ
  [System] Client inay4_zZ da ket noi.
  [Group] inay4_zZ da tham gia nhom lop-hoc-01
  ```

### 8.3. Kết quả 3 thí nghiệm lỗi `PingSignalR`

| STT | Thí nghiệm lỗi | Kết quả thực tế ghi nhận | Nguyên nhân |
|---|---|---|---|
| 1 | Chạy `Ping.Client` khi `Ping.Api` chưa chạy | Ném `HttpRequestException: No connection could be made because the target machine actively refused it. (localhost:5200)` | Client phải gọi HTTP negotiate trước khi mở WebSocket; cổng `5200` chưa lắng nghe nên kết nối bị từ chối ở tầng TCP. |
| 2 | Đổi sai đường dẫn Hub thành `/hub/ping` (`--wrong-hub`) | Ném `HttpRequestException: Response status code does not indicate success: 404 (Not Found).` | Server chỉ ánh xạ `MapHub<PingHub>("/hubs/ping")`, không có route `/hub/ping`. |
| 3 | Đổi sai tên sự kiện lắng nghe thành `EchoRespone` (`--wrong-event`) | Không báo lỗi biên dịch hay runtime, vẫn in `[System]`, `[Group]`, `[Broadcast]`, nhưng **không in `[Echo]`** | SignalR định tuyến sự kiện theo chuỗi tên phương thức ở client; nếu sai chính tả, client lặng lẽ bỏ qua thông điệp. |

---

## 9. Kết quả chạy thực tế `RealtimeSubmissionSystem` (EduSubmit Realtime)

### 9.1. Luồng E2E chuẩn (`SV001`)

```text
Da ket noi SignalR.
Chon bai tap: 1 - Bai tap SignalR
Da tao luot nop: a84ee08c-2291-4773-8e0f-72ba571e7b5b
Trang thai REST ban dau: received
Dang cho thong bao trang thai tu may chu...
Thong bao SignalR: a84ee08c... -> processing luc 15:02:49
Thong bao SignalR: a84ee08c... -> graded luc 15:02:51
Trang thai doc lai bang REST: graded
```

Log tương ứng trên máy chủ `Submission.RealtimeApi`:

```text
[Hub] + gLeYHRif ket noi
[Hub] gLeYHRif theo doi submission:a84ee08c-2291-4773-8e0f-72ba571e7b5b
[Push] submission:a84ee08c-2291-4773-8e0f-72ba571e7b5b -> processing
[Push] submission:a84ee08c-2291-4773-8e0f-72ba571e7b5b -> graded
```

> Hai thông báo `processing` và `graded` đều được máy chủ chủ động đẩy qua SignalR sau ~1s và ~2s mà máy khách **không cần polling `GET` liên tục**.

### 9.2. Kết quả kiểm thử HTTP (`requests.http` – 10 trường hợp)

| STT | Request | Mã HTTP mong đợi | Mã HTTP thực tế | Kết quả ghi nhận |
|---|---|---|---|---|
| 1 | `GET /` | 200 | 200 | `{"service":"Submission.RealtimeApi","status":"running"}` |
| 2 | `GET /api/assignments` | 200 | 200 | Trả về 3 bài tập mẫu (Id 1, 2 đang mở; Id 3 đã đóng) |
| 3 | `POST /api/assignments/1/submissions` (hợp lệ) | 201 | 201 | Tạo lượt nộp `status: "received"`, có `receivedAt`, `updatedAt` |
| 4 | `GET /api/submissions/{id}` | 200 | 200 | Mới tạo trả `"received"`; sau ~3s đọc lại trả `"graded"` |
| 5 | `POST /api/assignments/1/submissions` (rỗng `studentCode`) | 400 | 400 | `{"code":"INVALID_SUBMISSION","message":"StudentCode khong duoc de trong."}` |
| 6 | `POST /api/assignments/3/submissions` (bài tập đã đóng) | 400 | 400 | `{"code":"ASSIGNMENT_CLOSED","message":"Bai tap #3 da dong han nop."}` |
| 7 | `POST /api/assignments/999/submissions` (không tồn tại) | 404 | 404 | `{"code":"ASSIGNMENT_NOT_FOUND","message":"Khong tim thay bai tap #999."}` |
| 8 | `GET /api/submissions/00000000-0000-0000-0000-000000000000` | 404 | 404 | `{"code":"SUBMISSION_NOT_FOUND","message":"Khong tim thay luot nop ..."}` |
| 9 | `POST /hubs/submissions/negotiate?negotiateVersion=1` | 200 | 200 | Trả về `connectionId`, `connectionToken`, transport list |
| 10 | `POST /hub/submissions/negotiate?negotiateVersion=1` (sai URL hub) | 404 | 404 | HTTP 404 Not Found |

---

## 10. Bảng 5 thí nghiệm phân tán EduSubmit Realtime

| STT | Thí nghiệm | Dự đoán | Kết quả chạy thực tế | Nguyên nhân | Bài học rút ra |
|---|---|---|---|---|---|
| 1 | Chạy đồng thời hai máy khách `SV001` và `SV002` | Mỗi sinh viên chỉ nhận thông báo của lượt nộp mình vừa tạo, không nhận nhầm bài của người khác | `SV001` (`40a06a8f...`) chỉ nhận `processing` và `graded` của `40a06a8f...`; `SV002` (`d2c1d5a0...`) chỉ nhận của `d2c1d5a0...` | Server quản lý group `submission:{id}` qua `SubmissionGroups` và đẩy bằng `Clients.Group(...)` thay vì `Clients.All` | Dùng SignalR Group theo mã tài nguyên (`submission:{id}`) để cách ly dữ liệu từng người dùng |
| 2 | Chạy `Submission.RealtimeClient` khi máy chủ chưa hoạt động | Quá trình `StartAsync()` kết nối tới Hub bị lỗi ngay trước khi gọi REST | Ném `HttpRequestException: No connection could be made because the target machine actively refused it. (localhost:5000)` | Client phải thực hiện bước negotiate HTTP tới `/hubs/submissions` nhưng cổng `5000` chưa mở | Cần bắt lỗi kết nối mạng khi khởi tạo client và kiểm tra dịch vụ đích đã sẵn sàng chưa |
| 3 | Đổi sai đường dẫn `/hubs/submissions` thành `/hub/submissions` (`--wrong-hub`) | Kết nối SignalR thất bại với mã 404 ngay tại bước negotiate | Ném `HttpRequestException: Response status code does not indicate success: 404 (Not Found).` | Server ánh xạ `MapHub<SubmissionHub>("/hubs/submissions")`, endpoint `/hub/submissions` không tồn tại | Endpoint Hub là hợp đồng giao tiếp bắt buộc phải khớp chính xác giữa Server và Client |
| 4 | Đổi sai tên sự kiện `SubmissionStatusChanged` thành `SubmissionStatusChange` (`--wrong-event`) | Kết nối và `WatchSubmission` vẫn chạy nhưng client chờ đến hết timeout, rồi REST GET vẫn thấy `graded` | Server log `[Push] ... -> processing` và `graded`, nhưng client in `Qua thoi gian cho thong bao graded.` sau 10s; sau đó `Trang thai doc lai bang REST: graded` | SignalR gửi event theo chuỗi tên (`SubmissionStatusChanged`); sai tên làm handler client không được kích hoạt và không ném exception | Định nghĩa hằng số chung cho tên sự kiện; luôn cài timeout (`Task.WhenAny`) để không treo vô hạn |
| 5 | Chờ 4 giây rồi mới gọi `WatchSubmission` (`--late-watch`) | Quá trình chấm 3 giây đã kết thúc trước khi vào group, nên client lỡ thông báo và phải lấy trạng thái qua REST | Log server `[Push] submission:f961e8af... -> processing` và `graded` xuất hiện **trước** `[Hub] ... theo doi submission:f961e8af...`; client hết 10s timeout và đọc `Trang thai doc lai bang REST: graded` | SignalR là kênh push thời gian thực (fire-and-forget), không lưu lại message đã phát trước thời điểm client join group | Phải gọi `WatchSubmission` ngay sau khi tạo submission, và luôn dùng **REST GET** làm nguồn sự thật để đồng bộ lại trạng thái nếu bỏ lỡ event |

---

## 11. Trả lời 3 câu hỏi ôn tập

1. **Máy chủ có thể chủ động báo cho máy khách không?**
   - **Có.** Khi client mở kết nối SignalR tới Hub (`/hubs/ping` hoặc `/hubs/submissions`), server giữ kênh giao tiếp hai chiều liên tục (ưu tiên WebSockets). Ngay cả từ tác vụ chạy nền ngoài Hub, server vẫn dùng `IHubContext<SubmissionHub>` để chủ động đẩy thông điệp (`SubmissionStatusChanged`) xuống đúng client hoặc đúng group mà không cần client phải hỏi lại liên tục.

2. **REST và SignalR chia việc như thế nào?**
   - **REST (Request–Response):** Đảm nhận các thao tác nghiệp vụ có cấu trúc rõ ràng và trạng thái bền vững: lấy danh sách bài tập (`GET /api/assignments`), tạo lượt nộp mới và kiểm tra hợp lệ (`POST .../submissions` trả `201 Created` hoặc `400`/`404`), và truy vấn lại trạng thái chính xác khi cần đối chiếu hoặc phục hồi (`GET /api/submissions/{id}`).
   - **SignalR (Server Push / Event Stream):** Đảm nhận việc truyền thông báo thay đổi trạng thái theo thời gian thực (`processing`, `graded`) tới các client đã đăng ký theo dõi (`WatchSubmission`), giúp loại bỏ polling tốn tài nguyên.

3. **Nếu đứt mạng đúng lúc máy chủ gửi `graded` thì xử lý thế nào?**
   - Vì SignalR không tự động phát lại (replay) các thông điệp bị lỡ trong lúc mất kết nối, client cần kết hợp hai lớp phòng thủ:
     1. Bật `WithAutomaticReconnect()` để tự nối lại kết nối SignalR khi mạng khôi phục, và trong sự kiện `Reconnected` phải đăng ký lại `WatchSubmission(submissionId)` vì `ConnectionId` mới chưa nằm trong group cũ.
     2. Luôn dùng timeout (`Task.WhenAny` với `TaskCompletionSource`) và gọi **REST `GET /api/submissions/{id}`** ngay sau khi kết nối lại hoặc hết timeout để đồng bộ trạng thái cuối cùng từ nguồn dữ liệu chính xác trên server.

---

## 12. Các lỗi gặp phải và cách khắc phục

1. **Lỗi truy cập thư mục NuGet mặc định của hệ thống (`AppData\Roaming\NuGet`):**
   - **Cách khắc phục:** Thiết lập `APPDATA` và `DOTNET_CLI_HOME` về thư mục cục bộ và tạo `nuget.config` / `Directory.Build.props` trong `Tuan3/`, sử dụng `dotnet build --no-restore -m:1` với gói đã cache cục bộ.
2. **PowerShell 5.1 làm mất dấu nháy kép JSON khi gọi `curl.exe -d '{...}'`:**
   - **Cách khắc phục:** Truyền body JSON bằng tệp tạm qua cờ `--data-binary "@file.json"` hoặc dùng file `.http` trong IDE để đảm bảo body `Content-Type: application/json` hợp lệ.
3. **Thứ tự thao tác và tên đường dẫn có dấu cách khi chạy `Start-Process`:**
   - **Cách khắc phục:** Bọc đường dẫn DLL chứa dấu cách (do tên thư mục sinh viên) trong dấu ngoặc kép khi truyền qua `ArgumentList` và dùng `SubmissionGroups` chuẩn hóa khóa nhóm `submission:{id}`.
