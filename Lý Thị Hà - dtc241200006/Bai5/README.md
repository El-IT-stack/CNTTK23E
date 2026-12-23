# BÁO CÁO BÀI TẬP THỰC HÀNH 5: GIAO TIẾP GIỮA CÁC DỊCH VỤ VỚI gRPC

**Học phần:** Phát triển ứng dụng phân tán  
**Hệ thống:**
1. **`CalcGrpc`** — Phần 2: Luyện kỹ thuật gRPC (Unary, Lỗi/Deadline/Hủy, Server Streaming + Luyện tập `Sqrt`, `Countdown`)
2. **`GrpcSubmissionSystem` (EduSubmit gRPC)** — Phần 3: Tách EduSubmit thành API biên REST (`Submission.GrpcApi`, cổng `5000`) gọi dịch vụ chấm nội bộ gRPC (`Grading.GrpcService`, cổng `5101`) + đầy đủ



## 1. Cấu trúc thư mục `Bai5` và Hướng dẫn chạy


Bai5/
├─ README.md                                       # Báo cáo thiết kế, giải thích, số đo, phá thử và ôn tập 
Bài 5
├─ CalcGrpc/                                       # Phần 2: Ví dụ luyện kỹ thuật gRPC (cổng 5200)
│  ├─ CalcGrpc.slnx
│  ├─ .gitignore
│  ├─ requests.http                                # Ca phá thử HTTP/1.1 -> cổng gRPC HTTP/2 only (400)
│  └─ src/
│     ├─ CalcGrpcService/                          # Máy chủ gRPC (cổng 5200, HTTP/2)
│     │  ├─ Protos/calculator.proto                # 7 rpc (4 phép tính + MultiplicationTable + Sqrt + Countdown)
│     │  ├─ Services/CalculatorService.cs
│     │  ├─ appsettings.json                       # Kestrel EndpointDefaults Protocols = Http2
│     │  └─ Program.cs
│     └─ CalcGrpcClient/                           # Máy khách console gọi gRPC
│        └─ Program.cs
└─ GrpcSubmissionSystem/                           # Phần 3: EduSubmit gRPC + BT1, BT2, BT3, BT4
   ├─ GrpcSubmissionSystem.slnx
   ├─ .gitignore
   ├─ requests.http                                # 12 ca kiểm thử REST ở cổng 5000 (và phá thử 503, HTTP/2)
   └─ src/
      ├─ Grading.GrpcService/                      # Dịch vụ chấm nội bộ gRPC (cổng 5101, HTTP/2)
      │  ├─ Protos/grading.proto                   # GradeSubmission + BT1 GetSubmissionHistory + BT2 WatchSubmissions
      │  ├─ Protos/notification.proto              # BT4: Hợp đồng thiết kế dịch vụ thông báo
      │  ├─ Services/GradeHistoryStore.cs          # Kho lịch sử trong bộ nhớ + Channel<GradeRecord> cho BT2
      │  ├─ Services/GradingService.cs
      │  ├─ appsettings.json                       # Kestrel Protocols = Http2
      │  └─ Program.cs
      ├─ Submission.GrpcApi/                       # API biên REST (cổng 5000) -> gọi gRPC (:5101)
      │  ├─ appsettings.json                       # "GradingUrl": "http://localhost:5101"
      │  └─ Program.cs                             # GET /, POST /api/submissions, GET /history, POST /api/grading (BT3)
      └─ Submission.GrpcClient/                    # Console client: đo JSON/Protobuf + BT1 + BT2 + BT3 (100 lần)
         └─ Program.cs
```

### Cách biên dịch và chạy

**A. Chạy Phần 2 — `CalcGrpc` (2 cửa sổ terminal):**
```powershell
cd CalcGrpc
dotnet build CalcGrpc.slnx

# Cửa sổ 1 - Máy chủ gRPC (cổng 5200, HTTP/2)
dotnet run --project src/CalcGrpcService --urls http://localhost:5200

# Cửa sổ 2 - Máy khách Console
dotnet run --project src/CalcGrpcClient -- http://localhost:5200
```

**B. Chạy Phần 3 — `GrpcSubmissionSystem` (EduSubmit gRPC, 3 cửa sổ terminal):**
```powershell
cd GrpcSubmissionSystem
dotnet build GrpcSubmissionSystem.slnx

# Cửa sổ 1 - Dịch vụ chấm bài nội bộ gRPC (cổng 5101, HTTP/2)
dotnet run --project src/Grading.GrpcService --urls http://localhost:5101

# Cửa sổ 2 - API biên REST (cổng 5000)
dotnet run --project src/Submission.GrpcApi --urls http://localhost:5000

# Cửa sổ 3 - Gửi bài qua REST bằng PowerShell (hoặc mở requests.http bằng REST Client)
Invoke-RestMethod -Method Post -Uri http://localhost:5000/api/submissions -ContentType "application/json" -Body '{"assignmentId":1,"studentId":"SV001","answerText":"gRPC dung hop dong .proto de tao client stub va server stub."}'

# Hoặc chạy máy khách gRPC trực tiếp (đo JSON/Protobuf + BT1 + BT2 + BT3 100 lần)
dotnet run --project src/Submission.GrpcClient -- http://localhost:5101 http://localhost:5000
```

---

## 2. Trả lời 3 câu hỏi đặt vấn đề đầu giờ 

1. **Hàm chấm bài `Grade(bai)` chuyển sang một máy khác. Có cách nào để chỗ gọi vẫn chỉ viết một dòng "gọi hàm" như cũ không?**
   - **Có**, bằng **gRPC (RPC)**: chỗ gọi chỉ viết `var reply = await gradingClient.GradeSubmissionAsync(req);`. Toàn bộ công việc đóng gói nhị phân Protobuf (*marshalling*), truyền qua mạng HTTP/2 và mở gói (*unmarshalling*) do **client stub** và **server stub** sinh tự động từ tệp `.proto` đảm nhận. Tuy nhiên khác với gọi hàm cục bộ, lời gọi qua mạng có thể hỏng (máy chủ tắt, rớt mạng, quá hạn) nên bắt buộc phải bắt `RpcException`, đặt `deadline` và truyền `CancellationToken`.

2. **Vì sao trình duyệt của sinh viên KHÔNG gọi thẳng dịch vụ chấm bài, mà phải đi qua API nộp bài?**
   - Có hai lý do chính:
     1. **Kỹ thuật giao thức:** `Grading.GrpcService` chỉ lắng nghe **HTTP/2 + Protobuf** (mở bằng trình duyệt sẽ nhận ngay lỗi `400 An HTTP/1.x request was sent to an HTTP/2 only endpoint.`), trình duyệt không gọi gRPC thuần trực tiếp được.
     2. **Kiến trúc & bảo mật:** Dịch vụ chấm bài là **API nội bộ** nằm sau tường lửa, không được phép lộ ra ngoài để sinh viên tự ý gọi. `Submission.GrpcApi` đóng vai trò **cổng biên (gateway)** xác thực, kiểm tra đầu vào JSON, chuyển sang Protobuf gọi gRPC vào trong rồi trả JSON thân thiện cho người dùng.

3. **Cùng một bài nộp, gửi bằng JSON (REST) và bằng Protobuf (gRPC): bên nào nhỏ hơn, nhỏ hơn khoảng bao nhiêu phần trăm?**
   - **Protobuf nhỏ hơn rõ rệt** vì không gửi tên trường văn bản mà chỉ gửi **số thứ tự trường (field number)** và giá trị nhị phân.
   - Theo số đo thực tế trên bài nộp mẫu 60 ký tự:
     - **1 yêu cầu:** Protobuf = `74 B + 5 B khung = 79 B` so với JSON = `134 B` (**bằng 59.0%**, tức **nhỏ hơn 41.0%**).
     - **Tổng yêu cầu + phản hồi:** Protobuf = `163 B` so với JSON = `261 B` (**bằng 62.5%**, tức **nhỏ hơn 37.5%**).
     - **100 lần gọi tính cả byte thật trên socket (có header HTTP/2 và khung gRPC):** Protobuf = `44 071 B` so với REST = `56 300 B` (**bằng 78.3%**, tức **nhỏ hơn 21.7%**).

---

## 3. Thiết kế EduSubmit gRPC — 5 câu hỏi thiết kế 

| # | Trụ cột thiết kế | Câu trả lời áp dụng cho EduSubmit (`GrpcSubmissionSystem`) |
| :-: | :--- | :--- |
| **①** | **Ranh giới** | Máy khách bên ngoài (trình duyệt, PowerShell, REST Client) chỉ gọi vào API biên `Submission.GrpcApi` qua **REST/JSON** (cổng `5000`). Bên trong, `Submission.GrpcApi` gọi dịch vụ nội bộ `Grading.GrpcService` qua **gRPC/Protobuf** (cổng `5101`). Vì API biên cần điểm số ngay để trả về cho sinh viên nên dùng **RPC đồng bộ về logic** (`await`). |
| **②** | **Thủ tục** | Đặt tên theo **động từ**:<br>- `rpc GradeSubmission` (**Unary**): chấm 1 bài nộp và trả 1 kết quả.<br>- `rpc GetSubmissionHistory` (**Unary — BT1**): lấy danh sách lịch sử bài đã chấm của một sinh viên.<br>- `rpc WatchSubmissions` (**Server Streaming — BT2**): theo dõi luồng bài vừa được chấm theo thời gian thực cho một sinh viên. |
| **③** | **Thông điệp** | - `GradeSubmissionRequest`: `submission_id = 1`, `assignment_id = 2`, `student_id = 3`, `answer_text = 4`.<br>- `GradeSubmissionReply`: `submission_id = 1`, `score = 2`, `feedback = 3`, `grader = 4`.<br>- `HistoryRequest`: `student_id = 1`; `HistoryReply`: `student_id = 1`, `repeated GradeRecord records = 2`.<br>- `GradeRecord`: `submission_id = 1`, `assignment_id = 2`, `student_id = 3`, `score = 4`, `feedback = 5`, `graded_at = 6`.<br>- `WatchRequest`: `student_id = 1`. |
| **④** | **Lỗi và thời gian** | - Dữ liệu sai (thiếu `student_id` trong BT1) → dịch vụ gRPC ném `RpcException(StatusCode.InvalidArgument)`.<br>- Dữ liệu thiếu `answerText` hoặc `studentId` ở REST biên → trả `400 Bad Request` (không đẩy `null` xuống Protobuf gây `500`).<br>- Mọi lời gọi gRPC từ API biên đều đặt **`deadline: 3 giây`** và truyền **`HttpContext.RequestAborted`** để tự hủy nếu người dùng ngắt kết nối.<br>- Khi dịch vụ chấm tắt (`Unavailable`) hoặc quá hạn (`DeadlineExceeded`), API biên bắt `RpcException` và trả **`503 Service Unavailable`** thay vì để văng `500`. |
| **⑤** | **Kết nối** | - Dịch vụ chấm lắng nghe tại `http://localhost:5101` với cấu hình Kestrel `"Protocols": "Http2"`.<br>- `Submission.GrpcApi` đọc địa chỉ từ `appsettings.json` (`"GradingUrl": "http://localhost:5101"`), đăng ký `GrpcChannel` và `GradingServiceClient` dạng `Singleton` trong DI để tái sử dụng 1 kết nối HTTP/2 duy nhất.<br>- Tệp hợp đồng `grading.proto` chỉ đặt duy nhất tại `Grading.GrpcService/Protos/grading.proto`; phía dịch vụ dùng `GrpcServices="Server"`, còn `Submission.GrpcApi` và `Submission.GrpcClient` cùng trỏ tới tệp đó bằng đường dẫn tương đối `..\Grading.GrpcService\Protos\grading.proto` với `GrpcServices="Client"`. |

---

## 4. Giải thích kỹ thuật trọng tâm 

### 4.1. Vì sao phải khai báo `GrpcServices="Server"` và `GrpcServices="Client"`?
- Công cụ **`Grpc.Tools`** (`protoc` + plugin C#) chạy tự động mỗi lần `dotnet build` để biên dịch tệp `.proto` thành mã C# đặt trong thư mục `obj/Debug/net10.0/Protos/` (tuyệt đối **không mở sửa tay và không commit `obj/`**):
  - **`GrpcServices="Server"`** (trong `CalcGrpcService.csproj`, `Grading.GrpcService.csproj`): sinh các lớp **Message** (`*.cs`) + **lớp cơ sở phía máy chủ** (`Calculator.CalculatorBase`, `GradingService.GradingServiceBase`) để dịch vụ **kế thừa và `override`** các phương thức nghiệp vụ.
  - **`GrpcServices="Client"`** (trong `CalcGrpcClient.csproj`, `Submission.GrpcApi.csproj`, `Submission.GrpcClient.csproj`): sinh các lớp **Message** + **lớp Client Stub** (`Calculator.CalculatorClient`, `GradingService.GradingServiceClient`) để bên gọi chỉ cần khởi tạo từ `GrpcChannel` và gọi `*Async(...)`.
- Nhờ **dùng chung đúng 1 tệp `.proto`** cho cả hai phía, mọi sự lệch hợp đồng (ví dụ đổi tên `rpc` mà quên sửa code) sẽ bị phát hiện ngay **lúc biên dịch (`CS0115`)** chứ không chờ đến lúc chạy mới phát sinh lỗi.
- Điểm đặc biệt của `Submission.GrpcApi`: dù là một dự án Web API (`Microsoft.NET.Sdk.Web`), nó lại khai báo `GrpcServices="Client"` vì vai trò của nó là nhận REST từ bên ngoài và **gọi gRPC** vào bên trong.

### 4.2. Phân biệt API hướng máy khách (bên ngoài) và API nội bộ (bên trong)

| Tiêu chí | API hướng máy khách (Biên ngoài) | API nội bộ (Biên trong, sau tường lửa) |
| :--- | :--- | :--- |
| **Mục đích** | Phục vụ trình duyệt, ứng dụng di động, đối tác bên thứ ba | Giao tiếp giữa các dịch vụ trong cùng hệ thống |
| **Công nghệ** | REST (Bài 2), SignalR (Bài 3), GraphQL (Bài 4) | gRPC (Bài 5), Hàng đợi thông điệp RabbitMQ (Bài 6) |
| **Định dạng & Giao thức** | JSON văn bản (dễ đọc), HTTP/1.1 hoặc HTTP/2 | Protobuf nhị phân gọn nhẹ, HTTP/2 (multiplexing, nén header) |
| **Hợp đồng & Kiểu** | OpenAPI/Swagger hoặc SDL (kiểm tra lúc chạy) | Tệp `.proto` sinh mã hai đầu (kiểm tra lúc biên dịch) |
| **Ưu tiên thiết kế** | Dễ khám phá, tương thích ngược, tận dụng cache HTTP/CDN | Hiệu năng cao, độ trễ thấp, kiểu chặt, hỗ trợ streaming |

**Đáp án 4 tình huống chọn công nghệ EduSubmit (Slide 24–25):**
- **A. Ứng dụng di động SV xem điểm các bài đã nộp → `REST` (hoặc `GraphQL`):** Người dùng gọi từ bên ngoài qua Internet; cần chuẩn web, JSON dễ gỡ lỗi, hỗ trợ tốt trên di động.
- **B. API nộp bài hỏi dịch vụ "Kiểm tra đạo văn" ~50 lần/giây, cần câu trả lời ngay → `gRPC Unary`:** Giao tiếp nội bộ dịch vụ–dịch vụ, tần suất cao, cần phản hồi đồng bộ với độ trễ thấp.
- **C. Gửi email nhắc hạn nộp cho 300 SV lúc 20:00 → `Hàng đợi (RabbitMQ)`:** Không cần chờ kết quả ngay, 300 tác vụ độc lập, dịch vụ gửi mail có thể chậm hoặc tạm tắt.
- **D. Bảng điều khiển GV xem tiến độ chấm liên tục giữa 2 dịch vụ nội bộ → `gRPC Server Streaming`:** Nội bộ, đăng ký 1 lần để nhận luồng cập nhật liên tục (đoạn cuối đẩy ra trình duyệt GV sẽ dùng `SignalR`).

### 4.3. Bảng số đo thực tế JSON vs Protobuf và Giải thích

| Phép đo (chạy thực tế trên máy) | REST / JSON | gRPC / Protobuf | Tỷ lệ gRPC / REST | Nhận xét |
| :--- | :---: | :---: | :---: | :--- |
| **Nội dung 1 yêu cầu**  | `134 byte` | `74 B + 5 B khung = 79 byte` | **59.0%** *(giảm 41.0%)* | Protobuf bỏ toàn bộ tên khóa JSON (`submissionId`, `answerText`...), chỉ gửi mã trường (`08`, `10`, `1A`, `22`) |
| **Nội dung 1 phản hồi** | `127 byte` | `79 B + 5 B khung = 84 byte` | **66.1%** *(giảm 33.9%)* | Gọn hơn 43 byte so với JSON |
| **Tổng nội dung (Yêu cầu + Phản hồi)** | `261 byte` | `163 byte` | **62.5%** *(giảm 37.5%)* | Tiết kiệm 98 byte mỗi lượt trao đổi |
| **BT3: 100 lần gọi — byte thật trên socket** *(gồm header + khung)* | Gửi `27 200 B` + Nhận `29 100 B` = **`56 300 byte`** | Gửi `32 390 B` + Nhận `11 681 B` = **`44 071 byte`** | **78.3%** *(giảm 21.7%)* | Khung HTTP/2 + header gRPC làm khoảng cách thu hẹp so với 62.5%, nhưng tổng băng thông vẫn tiết kiệm ~22% |
| **BT3: 100 lần gọi — thời gian trên `localhost`** | **`48.40 ms`** | **`49.02 ms`** | ~101% *(tương đương)* | Trên cùng máy (`localhost`) độ trễ mạng ≈ 0, gói tin nhỏ nên gRPC **không tự động nhanh hơn** REST |

- **Chuỗi byte Protobuf (hex) đo thật của `GradeSubmissionRequest`:**
  ```text
  08E907 1001 1A055356303031 223C675250432064756E6720686F7020646F6E67202E70726F746F2064652074616F20636C69656E7420737475622076612073657276657220737475622E
  ```
  - `08 E9 07`: trường số `1` (`submission_id`) = `1001` (mã hóa varint)
  - `10 01`: trường số `2` (`assignment_id`) = `1`
  - `1A 05 5356303031`: trường số `3` (`student_id`), dài 5 byte = `"SV001"`
  - `22 3C ...`: trường số `4` (`answer_text`), dài `0x3C = 60` byte
- **Kết luận hiệu năng:** Protobuf gọn hơn rõ rệt về dung lượng nội dung; lợi thế về **tốc độ** của gRPC thể hiện rõ nhất khi truyền **qua mạng thật có độ trễ**, gửi **nhiều lời gọi song song** (HTTP/2 multiplexing), **thông điệp lớn** nhiều trường hoặc **streaming**.

---

## 5. Kết quả chạy thực tế

### 5.1. Phần 2 — `CalcGrpc` (đã chạy thật 0 lỗi, 0 cảnh báo)


**Cài đặt và build thành công:**
![Cài đặt và build CalcGrpc 1](./anh1.png)
![Build lại CalcGrpc 2](./anh2.png)

**Chạy máy khách `CalcGrpcClient`:**
![Chạy CalcGrpcClient bước đầu](./anh3.png)
![Chạy CalcGrpcClient đầy đủ](./anh4.png)


```text
Da ket noi den CalcGrpcService tai http://localhost:5200.

=== 1. Goi Unary (4 phep tinh) ===
Add(10, 20) = 30
Subtract(10, 3) = 7
Multiply(7, 8) = 56
Divide(100, 4) = 25

=== 2. Ma loi, Deadline va Huy yeu cau ===
Divide(10, 0) -> Loi RPC: InvalidArgument - Khong the chia cho 0.
Add voi deadline qua khu -> Loi RPC: DeadlineExceeded
Add bi huy -> Loi RPC: Cancelled

=== 3. Server streaming: bang cuu chuong 7 (delay 200 ms) ===
  nhan dong  1: 7 x 1 = 7 ... nhan dong 10: 7 x 10 = 70

=== 4. Server streaming: bang cuu chuong 9 voi deadline 700 ms (delay 200 ms) ===
  nhan dong  1: 9 x 1 = 9
  nhan dong  2: 9 x 2 = 18
  nhan dong  3: 9 x 3 = 27
  nhan dong  4: 9 x 4 = 36
  -> Loi RPC: DeadlineExceeded sau 4 dong

=== 5. Pha thu: MultiplicationTable voi Number = 10 ===
MultiplicationTable(10) -> Loi RPC: InvalidArgument - So phai tu 1 den 9.

=== 6. Luyen tap Bai A: Sqrt(16) va Sqrt(-4) ===
Sqrt(16) = 4
Sqrt(-4) -> Loi RPC: InvalidArgument - So am khong co can bac hai.

=== 7. Luyen tap Bai B: Countdown(5) voi deadline 2.5 giay ===
  tick: 5
  tick: 4
  tick: 3
  -> Loi RPC: DeadlineExceeded (da nhan 3 phan tu: 5, 4, 3)
```

**Đáp án Luyện tập Bài C — Dự đoán mã trạng thái**
| Tình huống | Mã trạng thái gRPC | Giải thích |
| :--- | :--- | :--- |
| (1) Gọi `Sqrt` nhưng máy chủ chưa `override` | `Unimplemented` | Lớp cơ sở `CalculatorBase` mặc định ném `Unimplemented` |
| (2) Đặt `cancellationToken` hủy sau `100 ms` cho `Countdown(5)` | `Cancelled` | Nhận 1 phần tử (`5` ở thời điểm `0 s`) rồi bị hủy khi đang chờ `Task.Delay(1000)` |
| (3) Máy chủ ném `Exception` thường (không phải `RpcException`) | `Unknown` | gRPC ẩn chi tiết ngoại lệ nội bộ để bảo mật; lỗi nghiệp vụ luôn phải ném `RpcException` |
| (4) Máy chủ đang tắt | `Unavailable` | Không kết nối được tới subchannel |

### 5.2. Phần 3 — `GrpcSubmissionSystem` 
- **REST biên → gRPC nội bộ (`POST /api/submissions`):**
### 5.2. Phần 3 — `GrpcSubmissionSystem`

**Build thành công toàn bộ solution (`GrpcSubmissionSystem`):**
![Build GrpcSubmissionSystem](./edusubmit1.png)

- **REST biên → gRPC nội bộ (`POST /api/submissions`):**
  ![Chạy Grading.GrpcService và Submission.GrpcApi](./edusubmit2.png)
  ![Kiểm thử các ca REST hợp lệ và báo lỗi 400/415/405](./edusubmit5.png)
  - Câu trả lời 60 ký tự → `200 OK`: `{"submissionId":1001,"score":8,"feedback":"Bai nop co cau tra loi ro rang, du thong tin chinh.","grader":"Grading.GrpcService"}`
  - Câu trả lời `"ok"` → `200 OK`: `score = 3`
  - Câu trả lời dài `>= 80` ký tự → `200 OK`: `score = 10`
  - Cửa sổ `Grading.GrpcService` in log xác nhận lời gọi nội bộ: `[Grading] cham bai 1001 cua SV001: 8 diem`

- **Chạy trực tiếp `Submission.GrpcClient` (`http://localhost:5101`) — Đo JSON/Protobuf, BT1, BT2, BT3:**
  ![Chạy Submission.GrpcClient đo JSON/Protobuf](./edusubmit3.png)
  ![Kết quả chạy BT1 GetSubmissionHistory, BT2 WatchSubmissions và BT3](./edusubmit6.png)
  - **BT1 — `GetSubmissionHistory`:**
    - `GetSubmissionHistory("SV001")` trả đầy đủ danh sách các bài đã chấm (`repeated GradeRecord`), gồm `submission_id`, `assignment_id`, `student_id`, `score`, `feedback`, `graded_at`.
    - `GetSubmissionHistory("")` trả `RpcException: InvalidArgument - Thieu student_id.`.
  - **BT2 — `WatchSubmissions("SV001")` (Server Streaming):**
    - Khi chấm lần lượt bài `1002` (`SV001`, 6đ), `1003` (`SV002`, 8đ), `1004` (`SV001`, 10đ), luồng nhận đúng **2 sự kiện** (`1002` và `1004` của `SV001`, lọc bỏ `SV002`), sau đó hủy luồng sạch qua `CancellationToken` và dọn `Channel` trong khối `finally`.
    - **Khác biệt khi gỡ lỗi Server Streaming so với Unary:** Với Unary chỉ có 1 điểm vào và 1 điểm ra; còn với Server Streaming kết nối được giữ mở lâu, lỗi hoặc hủy (`DeadlineExceeded`, `Cancelled`) có thể xảy ra **giữa chừng** sau khi đã nhận được vài phần tử, cần đặt breakpoint bên trong vòng `await foreach`, xem log xen kẽ cả hai phía (máy chủ và máy khách), và luôn đảm bảo dọn tài nguyên đăng ký (`Unsubscribe`) trong `finally`.


  - Câu trả lời → `200 OK`: `{"submissionId":1001,"score":8,"feedback":"Bai nop co cau tra loi ro rang, du thong tin chinh.","grader":"Grading.GrpcService"}`
  - Câu trả lời`"ok"` → `200 OK`: `score = 3`
  - Câu trả lời → `200 OK`: `score = 10`
  - Cửa sổ `Grading.GrpcService` in log xác nhận lời gọi nội bộ: `[Grading] cham bai 1001 cua SV001: 8 diem`
- **BT1 — `GetSubmissionHistory`:**
  - `GetSubmissionHistory("SV001")` trả đầy đủ danh sách các bài đã chấm (`repeated GradeRecord`), gồm `submission_id`, `assignment_id`, `student_id`, `score`, `feedback`, `graded_at`.
  - `GetSubmissionHistory("")` trả `RpcException: InvalidArgument - Thieu student_id.`.
- **BT2 — `WatchSubmissions("SV001")` (Server Streaming):**
  - Khi chấm lần lượt bài `1002` (`SV001`, 6đ), `1003` (`SV002`, 8đ), `1004` (`SV001`, 10đ), luồng nhận đúng **2 sự kiện** (`1002` và `1004` của `SV001`, lọc bỏ `SV002`), sau đó hủy luồng sạch qua `CancellationToken` và dọn `Channel` trong khối `finally`.
  - **Khác biệt khi gỡ lỗi Server Streaming so với Unary:** Với Unary chỉ có 1 điểm vào và 1 điểm ra; còn với Server Streaming kết nối được giữ mở lâu, lỗi hoặc hủy (`DeadlineExceeded`, `Cancelled`) có thể xảy ra **giữa chừng** sau khi đã nhận được vài phần tử, cần đặt breakpoint bên trong vòng `await foreach`, xem log xen kẽ cả hai phía (máy chủ và máy khách), và luôn đảm bảo dọn tài nguyên đăng ký (`Unsubscribe`) trong `finally`.

---

## 6. Bảng Phá thử / Thí nghiệm 

### 6.1. Phá thử `CalcGrpc` (7 ca)

| STT | Thao tác | Dự đoán trước khi chạy | Kết quả thật | Giải thích |
| :-: | :--- | :--- | :--- | :--- |
| 1 | Mở `http://localhost:5200/` bằng trình duyệt / REST Client (HTTP/1.1) | Lỗi 400 do lệch phiên bản HTTP | `HTTP 400` — `"An HTTP/1.x request was sent to an HTTP/2 only endpoint."` | Kestrel cấu hình `Protocols: Http2` nên từ chối mọi yêu cầu HTTP/1.1. |
| 2 | Xóa khối `"Kestrel"` trong `appsettings.json` rồi chạy Client | Lỗi giao thức gRPC không kết nối được HTTP/2 | `RpcException: Internal ... HTTP_1_1_REQUIRED` | Chạy `http://` không TLS thì Kestrel mặc định chỉ dùng HTTP/1.1, bắt buộc phải ép `Http2`. |
| 3 | Tắt `CalcGrpcService` rồi chạy `CalcGrpcClient` | Lỗi `Unavailable` | `RpcException: Unavailable - Error connecting to subchannel.` | Hai tiến trình độc lập; máy chủ không chạy nên kênh gRPC không bắt tay được. |
| 4 | Đổi số thứ tự trong `.proto` phía máy khách: `a = 2; b = 1` | Không lỗi biên dịch nhưng kết quả trừ/chia bị đảo ngược sai | `Subtract(10, 3) = -7`, `Divide(100, 4) = 0.04` | Protobuf chỉ gửi **số thứ tự trường** trên dây → đổi số làm sai dữ liệu im lặng. |
| 5 | Đổi tên trong `.proto` phía máy khách: `so_thu_nhat = 1; so_thu_hai = 2` | Kết quả vẫn đúng vì giữ nguyên số 1 và 2 | `Subtract(10, 3) = 7`, `Divide(100, 4) = 25` | Tên trường không đi trên dây, chỉ dùng để sinh tên thuộc tính C#. |
| 6 | Gọi `MultiplicationTable` với `Number = 10` | Lỗi `InvalidArgument` | `RpcException: InvalidArgument - So phai tu 1 den 9.` | Máy chủ kiểm tra miền giá trị `1..9` trước khi đẩy dòng vào stream. |
| 7 | Đổi tên `rpc Add` thành `Cong` trong `.proto` nhưng không sửa `CalculatorService.cs` | Lỗi biên dịch | Lỗi build `CS0115: no suitable method found to override` | Lệch hợp đồng `.proto` bị phát hiện ngay lúc biên dịch (compile-time). |

### 6.2. Phá thử `EduSubmit gRPC` 

**Minh chứng chạy thực tế ca phá thử tắt dịch vụ chấm (`:5101`) trả về `HTTP 503 Service Unavailable`:**
![Phá thử tắt Grading.GrpcService trả về 503](./edusubmit4.png)


| STT | Thao tác | Dự đoán trước khi chạy | Kết quả thật | Giải thích |
| :-: | :--- | :--- | :--- | :--- |
| 1 | Tắt cửa sổ `Grading.GrpcService` (`:5101`) rồi gửi `POST /api/submissions` | API biên bắt `RpcException` và trả `503` | `HTTP 503 Service Unavailable` (`title: "Dich vu cham bai khong phan hoi"`, `gRPC Unavailable` / `DeadlineExceeded`) | Dịch vụ nội bộ chết; API biên xử lý gọn bằng `503` thay vì sập `500`. |
| 2 | Đổi `"GradingUrl"` trong `appsettings.json` sang cổng sai `5999` | API biên trả `503` | `HTTP 503` (`gRPC Unavailable`) | Sai địa chỉ dịch vụ nội bộ, không kết nối được. |
| 3 | Gửi JSON thiếu trường `answerText`: `{"assignmentId":1,"studentId":"SV001"}` | Code gốc giáo trình sẽ văng `500 ArgumentNullException`; sau khi sửa validation sẽ trả `400` | **Sau khi sửa:** `HTTP 400` — `{"error":"Thieu answerText (chuoi Protobuf khong nhan null)."}` | **Lỗi thật của code:** thuộc tính chuỗi của Protobuf không chấp nhận `null` nên gán trực tiếp sẽ ném `ArgumentNullException` (500). Đã khắc phục trong `Submission.GrpcApi/Program.cs` bằng kiểm tra `request.AnswerText is null` → trả `400 Bad Request`. |
| 4 | Gửi JSON hỏng cú pháp / thiếu `Content-Type` / gửi `GET /api/submissions` | Lần lượt trả `400` / `415` / `405` | `HTTP 400` / `HTTP 415` / `HTTP 405` | Tầng REST biên ngoài hoạt động đúng chuẩn HTTP giống Bài 2. |
| 5 | Mở `http://localhost:5101/` bằng trình duyệt / REST Client (HTTP/1.1) | Lỗi `400` do HTTP/2 only | `HTTP 400` — `"An HTTP/1.x request was sent to an HTTP/2 only endpoint."` | Dịch vụ nội bộ không phục vụ trình duyệt HTTP/1.1. |
| 6 | Xóa khối `Kestrel` trong `Grading.GrpcService/appsettings.json` | API biên trả `503` kèm `HTTP_1_1_REQUIRED` | `HTTP 503` (`gRPC Internal: HTTP_1_1_REQUIRED`) | Dịch vụ gRPC chạy `http://` không TLS bắt buộc phải cấu hình `Http2`. |
| 7 | Đổi `GrpcServices="Server"` trong `Submission.GrpcApi.csproj` | Lỗi build không thấy `GradingServiceClient` | Lỗi biên dịch: không tìm thấy `GradingService.GradingServiceClient` | `GrpcServices="Server"` chỉ sinh lớp cơ sở `GradingServiceBase`, không sinh Client Stub. |

---

## 7. Bài tập 4 — Thiết kế hợp đồng `notification.proto` 

Tệp nguồn đã lưu tại `GrpcSubmissionSystem/src/Grading.GrpcService/Protos/notification.proto`:

```protobuf
syntax = "proto3";

option csharp_namespace = "EduSubmit.Notification.Grpc";
package edusubmit.notification;

service NotificationService {
  rpc SendNotification (SendNotificationRequest) returns (SendNotificationReply);
  rpc WatchNotifications (WatchNotificationsRequest) returns (stream Notification);
}

enum NotificationKind {
  NOTIFICATION_KIND_UNSPECIFIED = 0;
  NOTIFICATION_KIND_GRADED = 1;
  NOTIFICATION_KIND_DEADLINE = 2;
  NOTIFICATION_KIND_ANNOUNCEMENT = 3;
}

message SendNotificationRequest {
  string student_id = 1;
  NotificationKind kind = 2;
  string title = 3;
  string body = 4;
}

message SendNotificationReply {
  string notification_id = 1;
  bool accepted = 2;
  string created_at = 3;
}

message WatchNotificationsRequest {
  string student_id = 1;
}

message Notification {
  string notification_id = 1;
  string student_id = 2;
  NotificationKind kind = 3;
  string title = 4;
  string body = 5;
  string created_at = 6;
}
```

**Giải thích lựa chọn thiết kế:**
- **`SendNotification` dùng Unary:** Bên gửi (ví dụ dịch vụ chấm bài sau khi chấm xong) gửi **1 thông báo** và cần biết ngay thông báo đã được tiếp nhận hay chưa (`accepted`, `notification_id`).
- **`WatchNotifications` dùng Server Streaming:** Dịch vụ/gateway đăng ký **1 lần** theo `student_id` và nhận liên tục nhiều đối tượng `Notification` đẩy về theo thời gian mà không cần thăm dò (polling) liên tục.
- **Quy tắc `enum` trong `proto3`:** Giá trị `0` (`NOTIFICATION_KIND_UNSPECIFIED = 0`) là bắt buộc để làm giá trị mặc định khi máy khách phiên bản cũ không gửi trường `kind`.

---

## 8. Trả lời câu hỏi Ôn tập và Thảo luận cuối chương 

### A. Phần Ôn tập

#### Câu 1: Vai trò của `client stub`, `server stub`; vẽ luồng dữ liệu của một lời gọi RPC
```mermaid
flowchart LR
    A["1. Mã máy khách<br/>Submission.GrpcApi"] -->|"Gọi GradeSubmissionAsync(req)"| B["2. Client Stub (SINH)<br/>GradingServiceClient"]
    B -->|"3. Marshalling -> Byte Protobuf<br/>qua HTTP/2"| C["4. Server Stub (SINH)<br/>GradingServiceBase"]
    C -->|"5. Unmarshalling -> gọi hàm"| D["6. Thủ tục thật<br/>GradingService.GradeSubmission"]
    D -->|"Trả GradeSubmissionReply"| C
    C -->|"Đóng gói Protobuf -> HTTP/2"| B
    B -->|"Mở gói -> trả kết quả"| A
```
- **Client Stub** (`GradingServiceClient`): Đóng vai trò đại diện cục bộ cho dịch vụ ở xa; tiếp nhận lời gọi hàm từ máy khách, đóng gói tham số thành byte Protobuf (*marshalling*), gửi qua kết nối HTTP/2, chờ phản hồi và mở gói (*unmarshalling*) trả về đối tượng C#.
- **Server Stub** (`GradingServiceBase`): Lắng nghe yêu cầu gRPC đến tuyến `/package.Service/Method`, mở gói byte Protobuf thành đối tượng request C#, gọi phương thức `override` của lập trình viên, rồi đóng gói giá trị trả về gửi ngược lại máy khách.

#### Câu 3: gRPC khác RPC cổ điển (DCE RPC, DCOM) ở ba trụ cột nào?
1. **Giao thức vận chuyển chuẩn Web `HTTP/2`:** Thay vì giao thức nhị phân riêng khó đi qua tường lửa, gRPC chạy trên HTTP/2 hỗ trợ ghép kênh nhiều luồng song song trên 1 kết nối TCP (*multiplexing*) và nén header (*HPACK*).
2. **Định dạng `Protocol Buffers` + hợp đồng `.proto`:** Đóng gói nhị phân cực gọn, đa ngôn ngữ (C#, Java, Go, Python, Node...) và sinh mã kiểm tra kiểu ngay lúc biên dịch.
3. **Bốn kiểu gọi linh hoạt:** Không chỉ dừng ở yêu cầu–phản hồi đơn lẻ (*Unary*), gRPC tích hợp sẵn *Server Streaming*, *Client Streaming* và *Bidirectional Streaming* trên HTTP/2.

#### Câu 5: So sánh Protobuf và JSON về kích thước, tốc độ, kiểm tra kiểu (dùng số đo của bài)
- **Kích thước:** Protobuf nhỏ hơn đáng kể vì không truyền tên trường (số đo thực tế của bài: yêu cầu `79 B` vs `134 B` = **59%**, tổng yêu cầu + phản hồi `163 B` vs `261 B` = **62.5%**, 100 lần trên socket `44 071 B` vs `56 300 B` = **78.3%**).
- **Tốc độ:** Protobuf đọc ghi byte theo khuôn nhị phân nên ít tốn CPU phân tích hơn JSON văn bản; tuy nhiên với gói tin nhỏ chạy trên cùng máy (`localhost`), số đo 100 lần của bài cho thấy thời gian gần tương đương (`49.02 ms` vs `48.40 ms`). Tốc độ chỉ vượt trội rõ trên mạng thật, gói tin lớn hoặc gọi song song.
- **Kiểm tra kiểu:** JSON kiểm tra kiểu lúc chạy (*runtime*), dễ lệch tên trường im lặng; Protobuf kiểm tra kiểu chặt ngay lúc biên dịch (*compile-time*) dựa trên mã sinh từ tệp `.proto` chung.

#### Câu 6: Ý nghĩa của `field number` (số thứ tự trường), vì sao không được đổi sau khi triển khai?
- Trong Protobuf, **tên trường không bao giờ được truyền trên dây mạng**; mỗi trường được nhận diện duy nhất bằng **`field number`** (ví dụ `submission_id = 1`, `assignment_id = 2`).
- Nếu đổi số thứ tự sau khi đã triển khai (ví dụ máy chủ giữ `a = 1; b = 2` còn máy khách đổi thành `a = 2; b = 1`), hệ thống **không báo lỗi** mà đọc chéo giá trị gây **sai dữ liệu im lặng** (đã chứng minh ở Phá thử #4 của `CalcGrpc`: `Subtract(10, 3) = -7`, `Divide(100, 4) = 0.04`). Vì vậy hợp đồng đã phát hành tuyệt đối không đổi số thứ tự và không đổi kiểu; muốn mở rộng chỉ thêm trường mới với số mới.

#### Câu 9: `GrpcServices="Server"` nghĩa là gì; `Submission.GrpcApi` khai báo thế nào?
- `GrpcServices="Server"` yêu cầu `Grpc.Tools` chỉ sinh các lớp Message và lớp cơ sở phía máy chủ (`XxxBase`) để cài đặt dịch vụ, không sinh mã máy khách.
- Trong `Submission.GrpcApi.csproj`, dù là dự án Web API nhưng nó đóng vai trò **bên gọi gRPC** tới `Grading.GrpcService`, nên phải khai báo **`GrpcServices="Client"`** trỏ tới tệp `.proto` chung:
  ```xml
  <ItemGroup>
    <Protobuf Include="..\Grading.GrpcService\Protos\grading.proto" GrpcServices="Client" />
  </ItemGroup>
  ```

#### Câu 10: Luồng đầy đủ `REST → gRPC → REST`, chỉ rõ ranh giới và định dạng
1. **Biên ngoài (Máy khách → `Submission.GrpcApi` cổng `5000`):** Máy khách gửi `POST /api/submissions` bằng **HTTP/1.1 + JSON** (`{"assignmentId":1,"studentId":"SV001","answerText":"..."}`). ASP.NET Core deserialize thành `record SubmitAssignmentRequest` và kiểm tra đầu vào.
2. **Biên trong (`Submission.GrpcApi` → `Grading.GrpcService` cổng `5101`):** API biên chuyển dữ liệu sang đối tượng Protobuf `GradeSubmissionRequest`, gọi `gradingClient.GradeSubmissionAsync(..., deadline: 3s)`. Client stub đóng gói thành **byte Protobuf (79 B)** truyền qua **HTTP/2** tới `/edusubmit.grading.GradingService/GradeSubmission`.
3. **Dịch vụ nội bộ (`Grading.GrpcService`):** Server stub mở gói Protobuf, chạy `GradingService.GradeSubmission` tính điểm (`8`), lưu lịch sử và đóng gói `GradeSubmissionReply` thành **byte Protobuf (84 B)** trả về qua **HTTP/2**.
4. **Biên ngoài (`Submission.GrpcApi` → Máy khách):** API biên chuyển `GradeSubmissionReply` thành `record SubmissionResult` và trả **HTTP `200 OK` + JSON** (hoặc `503` nếu dịch vụ nội bộ lỗi) về cho máy khách.

---

### B. Phần Thảo luận

#### 1. Dùng gRPC cho cả giao tiếp với trình duyệt: thách thức gì? Khi nào khả thi?
- **Thách thức:**
  1. *Hỗ trợ trình duyệt:* API `fetch`/`XHR` của trình duyệt không cho phép kiểm soát trực tiếp khung HTTP/2 và trailer `grpc-status` bắt buộc của gRPC thuần.
  2. *Gỡ lỗi:* Dữ liệu là nhị phân Protobuf nên không đọc trực tiếp được trong tab Network (DevTools) như JSON.
  3. *Bộ nhớ đệm (Caching):* Mọi lời gọi gRPC đều là `POST`, không tận dụng được cache trình duyệt/CDN dựa trên `GET` URL như REST.
  4. *Công cụ & bên thứ ba:* Đối tác ngoài phải có tệp `.proto` và sinh mã, khó tích hợp nhanh bằng `curl`/Swagger.
- **Khi nào khả thi:** Khi dùng **gRPC-Web** (qua proxy dịch như **Envoy** hoặc middleware `Grpc.AspNetCore.Web` trên ASP.NET Core) cho ứng dụng web nội bộ/SPA nơi đội ngũ kiểm soát cả frontend lẫn backend và cần dùng chung hợp đồng `.proto` kiểu chặt hoặc cần hiệu năng/streaming.

#### 2. Đổi kiểu hoặc xóa một trường trong `.proto`: máy khách cũ ra sao? Chiến lược quản lý phiên bản
- **Ảnh hưởng tới máy khách cũ:**
  - *Đổi kiểu không tương thích* (ví dụ `int32` sang `string`): mã wire-type thay đổi → máy khách cũ giải mã sai hoặc văng lỗi parse.
  - *Xóa trường rồi tái sử dụng lại số thứ tự đó cho trường mới*: máy khách cũ vẫn gửi dữ liệu cũ vào số thứ tự đó → máy chủ đọc nhầm thành dữ liệu của trường mới (lỗi ngầm nghiêm trọng).
- **Chiến lược quản lý phiên bản an toàn:**
  1. **Chỉ thêm trường mới với số mới** (tương thích ngược và xuôi: bên cũ tự bỏ qua trường lạ, bên mới nhận giá trị mặc định).
  2. **Dùng từ khóa `reserved`** cho số thứ tự và tên trường đã bỏ (ví dụ `reserved 5; reserved "old_field";`) để trình biên dịch `protoc` cấm tuyệt đối việc tái sử dụng nhầm.
  3. **Tạo `package` phiên bản mới** (ví dụ `package edusubmit.grading.v2;`) khi buộc phải thay đổi phá vỡ hợp đồng (*breaking change*), chạy song song `v1` và `v2` trong giai đoạn chuyển đổi.

#### 3. Chọn REST nội bộ, gRPC hay Hàng đợi cho giao tiếp API ↔ Dịch vụ chấm của EduSubmit? Vì sao?
- **Phụ thuộc trực tiếp vào thời gian chấm và yêu cầu chờ kết quả:**
  - **Chọn `gRPC` (như Bài 5)** khi việc chấm bài diễn ra **nhanh** (vài chục đến vài trăm mili giây — ví dụ chấm trắc nghiệm, kiểm tra cú pháp, chấm theo quy tắc đơn giản) và người dùng **cần nhận điểm ngay lập tức** sau khi bấm nộp.
  - **Chọn `Hàng đợi (RabbitMQ)` (sẽ học ở Bài 6)** khi việc chấm bài **tốn nhiều thời gian** (biên dịch code, chạy bộ test trong container mất 30 giây – 2 phút), lưu lượng nộp dồn dập cuối giờ, cần tránh sập hệ thống khi dịch vụ chấm tạm tắt và mở rộng nhiều worker chấm song song (chấm xong sẽ báo lại sinh viên qua `SignalR`).
  - **REST nội bộ** chỉ phù hợp khi hệ thống cực nhỏ, tần suất gọi rất thấp và nhóm chưa muốn thêm chi phí thiết lập `.proto`/HTTP/2.
