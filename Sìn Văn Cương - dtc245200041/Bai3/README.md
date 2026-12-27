## Bài PingsignalR
## Bước 1: Hoàn thành tạo dự án
![build](PingsignalR/picture/buoc1-build.png)
Thấy: Chạy build thành công.
Giải thích: Máy build thành công không lỗi.

## Bước 2: Hoàn thành tạo dự án
![negoriage](PingsignalR/picture/buoc2-build.png)
Thấy: Máy chủ chạy thành công và truy vấn hiện thông tin.
Giải thích: Máy chủ đã chạy và thông tin hiện đúng theo yêu cầu.

## Bước 3: Hoàn thành thêm code
![add](PingsignalR/picture/buoc3-add.png)
Thấy: Máy chủ chạy thành công..
Giải thích: Máy chủ đã chạy.

## Bước 4: In [Echo] cho máy khách
![echo](PingsignalR/picture/buoc4-echo.png)
Thấy: Chạy bên máy khách và in ra kết quả.
Giải thích: Kết nối An đến PingApi thành công.

## Bước 5: Chay nhom
![nhom](PingsignalR/picture/buoc5-nhom.png)
Thấy: Chạy cả 3 máy và in ra kết quả đúng.
Giải thích: Cả 3 kết nối điều thành công.

## Bước 6: Ket noi lai
![noilai](PingsignalR/picture/buoc6-noilai.png)
Thấy: Chạy và test thì nó in ra kết quả cần.
Giải thích: Kết nối trả kết quả đúng.

## Bước 7: 3 loi
![loi1](PingsignalR/picture/buoc7-loi1.png)
![loi2](PingsignalR/picture/buoc7-loi2.png)
![loi3](PingsignalR/picture/buoc7-loi3.png)


## Bài Edusubmission

## Bước 1: Hoàn thành tạo dự án và giải pháp
![build](RealtimeSubmissionSystem/picture/buoc1-build.png)
Thấy: Chạy lệnh `dotnet build` báo `Build succeeded. 0 Warning(s) 0 Error(s)`.
Giải thích: Khởi tạo solution `RealtimeSubmissionSystem`, project web API `Submission.RealtimeApi` cho máy chủ và console `Submission.RealtimeClient` cho máy khách, thêm gói `Microsoft.AspNetCore.SignalR.Client` cho máy khách thành công.

## Bước 2: REST API nộp bài với UpdatedAt và khóa đồng bộ dữ liệu
![rest](RealtimeSubmissionSystem/picture/buoc2-rest.png)
Thấy: Gửi lệnh `curl` POST nộp bài nhận về mã `201 Created`, header `Location: /api/submissions/{id}`, body chứa `"status":"received"` và trường `"updatedAt"`.
Giải thích: Máy chủ triển khai endpoint RESTful theo chuẩn Bài 2, bổ sung trường thời gian `UpdatedAt` để so sánh tính mới của thông tin và `lock(submissionsLock)` để đảm bảo an toàn luồng khi luồng HTTP và tác vụ nền cùng truy cập dữ liệu.

## Bước 3: SubmissionHub mỏng và quản lý nhóm submission:{id}
![negotiate](RealtimeSubmissionSystem/picture/buoc3-negotiate.png)
Thấy: Gọi POST `/hubs/submissions/negotiate` trả về `200 OK` kèm `connectionId` và danh sách các cơ chế truyền tải hỗ trợ (WebSockets, ServerSentEvents, LongPolling). Gọi sai đường dẫn `/hub/submissions` trả về `404 Not Found`.
Giải thích: Hub SignalR được ánh xạ đúng vào tuyến `/hubs/submissions`. Hub đóng vai trò cầu nối mỏng, chỉ thực hiện nhiệm vụ đưa kết nối của máy khách vào nhóm `submission:{id}` qua phương thức `WatchSubmission`.

## Bước 4: IHubContext và chấm bài tự động ở nền
![chamnen](RealtimeSubmissionSystem/picture/buoc4-chamnen.png)
Thấy: Sau khi POST tạo lượt nộp, gọi GET liên tiếp nhận đúng thứ tự trạng thái: ngay lập tức là `received`, sau ~1.5 giây chuyển sang `processing`, sau ~4 giây chuyển sang `graded`. Terminal máy chủ in nhật ký `[Push] submission:... -> processing` và `[Push] submission:... -> graded`.
Giải thích: Phương thức `SimulateGradingAsync` chạy nền độc lập (dùng `_ = Task`), không chặn luồng phản hồi HTTP 201. Tác vụ cập nhật dữ liệu trong bộ nhớ trước (`lock`) rồi dùng `IHubContext<SubmissionHub>` đẩy thông báo thời gian thực tới đúng nhóm.

## Bước 5: Máy khách mở hai kênh và kết nối SignalR
![client-ketnoi](RealtimeSubmissionSystem/picture/buoc5-client.png)
Thấy: Máy khách khởi động và in ra dòng: `Da ket noi SignalR.`
Giải thích: Máy khách khởi tạo `HubConnectionBuilder`, kích hoạt cơ chế tự động kết nối lại `WithAutomaticReconnect()`, đăng ký hàm `On<SubmissionStatusMessage>` trước khi gọi `StartAsync()` để sẵn sàng nhận sự kiện.

## Bước 6: Máy khách nộp bài, nhận thông báo thời gian thực và chốt REST
![client-chay](RealtimeSubmissionSystem/picture/buoc6-client.png)
Thấy: Máy khách in đủ 8 dòng theo đúng chuẩn bài học:
1. `Da ket noi SignalR.`
2. `Chon bai tap: 1 - Bai tap SignalR`
3. `Da tao luot nop: 85104c09-d131-47fd-8ac1-29e25ae120eb`
4. `Trang thai REST ban dau: received`
5. `Dang cho thong bao trang thai tu may chu...`
6. `Thong bao SignalR: 85104c09-... -> processing luc 10:00:45`
7. `Thong bao SignalR: 85104c09-... -> graded luc 10:00:47`
8. `Trang thai doc lai bang REST: graded`
Hai dòng thông báo SignalR cách nhau đúng khoảng 2 giây. Máy chủ in nhật ký theo dõi nhóm và đẩy trạng thái. Máy khách tự động thoát sau khi nhận xong `graded`.
Giải thích: Quy trình phối hợp chuẩn giữa REST và SignalR: REST tạo lượt nộp và chốt trạng thái nguồn sự thật; SignalR đẩy trạng thái tức thì theo đúng nhóm sinh viên mà không cần polling liên tục.

## Bước 7: 5 thí nghiệm phân tán
### Thí nghiệm 1: Chạy 2 máy khách SV001 và SV002 cùng lúc
![loi1](RealtimeSubmissionSystem/picture/buoc7-loi1.png)
Thấy: Mỗi máy khách chỉ nhận thông báo trạng thái về lượt nộp của chính mình (SV001 nhận tin mã 2e1c071e, SV002 nhận tin mã 523e1a3d), không hề bị lẫn lộn thông báo của nhau.
Giải thích: Cơ chế nhóm `submission:{id}` do máy chủ quản lý giúp phân tách chính xác người nhận, bảo đảm tính riêng tư cho sinh viên và tiết kiệm tối đa băng thông đường truyền.

### Thí nghiệm 2: Chạy máy khách khi máy chủ chưa chạy
![loi2](RealtimeSubmissionSystem/picture/buoc7-loi2.png)
Thấy: Máy khách ném ngoại lệ `HttpRequestException: Connection refused (localhost:5000)` và dừng ngay lập tức.
Giải thích: Lần kết nối đầu tiên (`StartAsync()`) nếu thất bại sẽ không được tự động thử lại. `WithAutomaticReconnect()` chỉ có tác dụng khôi phục cho các kết nối đã từng mở thành công trước đó.

### Thí nghiệm 3: Sửa WithUrl thành sai đường dẫn /hub/submissions
![loi3](RealtimeSubmissionSystem/picture/buoc7-loi3.png)
Thấy: Máy khách ném ngoại lệ `HttpRequestException: Response status code does not indicate success: 404 (Not Found)` tại bước bắt tay negotiate.
Giải thích: Lỗi xảy ra ngay ở bước bắt tay đầu tiên. Đường dẫn hub cấu hình ở máy khách phải khớp chính xác từng ký tự với định tuyến `MapHub` trên máy chủ (`/hubs/submissions`).

### Thí nghiệm 4: Sửa sai tên sự kiện On("SubmissionStatusChange")
![loi4](RealtimeSubmissionSystem/picture/buoc7-loi4.png)
Thấy: Không có bất kỳ lỗi biên dịch hay ngoại lệ nào xảy ra. Máy khách im lặng chờ thông báo, sau 10 giây in ra: `Qua thoi gian cho thong bao graded.` và đọc lại bằng REST vẫn ra `graded`.
Giải thích: Ở chiều hub gửi về máy khách (`SendAsync` -> `On`), nếu máy khách sai tên sự kiện thì máy khách chỉ đơn giản là bỏ qua gói tin mà không báo lỗi. Vì vậy khi không nhận được thông điệp, việc đầu tiên cần làm là so khớp tên sự kiện giữa hai bên.

### Thí nghiệm 5: Chờ 4 giây rồi mới gọi WatchSubmission (vào nhóm muộn)
![loi5](RealtimeSubmissionSystem/picture/buoc7-loi5.png)
Thấy: Máy khách bỏ lỡ cả 2 thông báo `processing` và `graded` của SignalR (hiện quá thời gian sau 10 giây). Tuy nhiên, khi gọi lại REST `GET /api/submissions/{id}`, máy khách vẫn nhận được trạng thái chính xác: `graded`.
Giải thích: SignalR không lưu trữ các thông điệp đã phát trong quá khứ, nên nếu kết nối/vào nhóm muộn thì tin nhắn sẽ bị mất. Tuy nhiên, REST là nguồn sự thật duy nhất của hệ thống, giúp máy khách luôn lấy lại được trạng thái cuối cùng đáng tin cậy.

### Bảng tổng hợp 5 thí nghiệm phân tán (Slide 59)
| # | Thí nghiệm | Dự đoán trước khi chạy | Kết quả thực tế | Bài học phân tán rút ra |
|---|---|---|---|---|
| 1 | Hai máy khách cùng lúc (SV001 & SV002) | Mỗi máy khách chỉ nhận thông báo về bài nộp của mình | Đúng dự đoán: Mỗi máy khách chỉ thấy mã lượt nộp vừa tạo | Nhóm `submission:{id}` phân tách phạm vi người nhận, đảm bảo riêng tư và tối ưu mạng. |
| 2 | Máy chủ chưa chạy | Báo lỗi không kết nối được và dừng | `HttpRequestException: Connection refused (localhost:5000)` | Lần nối đầu không được tự động thử lại; `WithAutomaticReconnect` chỉ cứu kết nối đã mở. |
| 3 | Sai đường dẫn `/hub/submissions` | Trả về mã lỗi 404 Not Found | `HttpRequestException: 404 (Not Found)` | Lỗi xảy ra ở bước negotiate; cấu hình `WithUrl` phải khớp từng chữ với `MapHub`. |
| 4 | Sai tên sự kiện chiều xuống | Máy khách không nhận được thông báo | Không lỗi; 10 giây sau in `Qua thoi gian cho thong bao graded.` | Sai tên chiều xuống = im lặng; kiểm tra so khớp tên giữa hai phía là ưu tiên hàng đầu. |
| 5 | Watch muộn 4 giây | Bị lỡ thông báo thời gian thực | Không nhận tin SignalR nào; REST đọc lại vẫn ra `graded` | Thông điệp thời gian thực có thể bị lỡ; quy tắc thiết kế: push để nhanh + REST để chắc. |

## Bước 8: Kiểm thử toàn diện với requests.http
![requests](RealtimeSubmissionSystem/picture/buoc8-requests.png)
Thấy: Toàn bộ 9/9 ca kiểm thử trong tệp `requests.http` đều trả về đúng mã trạng thái mong đợi:
- Ca 1: `GET /` -> `200 OK`
- Ca 2: `GET /api/assignments` -> `200 OK`
- Ca 3: `POST /api/assignments/1/submissions` (hợp lệ) -> `201 Created` kèm header `Location`
- Ca 4: `GET /api/submissions/{id}` -> `200 OK` (chuyển đổi từ received -> processing -> graded)
- Ca 5: `POST` thiếu dữ liệu sinh viên/repo -> `400 Bad Request` (`INVALID_SUBMISSION`)
- Ca 6: `POST` vào bài tập 999 không tồn tại -> `404 Not Found` (`ASSIGNMENT_NOT_FOUND`)
- Ca 7: `GET` lượt nộp với Guid rỗng -> `404 Not Found` (`SUBMISSION_NOT_FOUND`)
- Ca 8: `POST /hubs/submissions/negotiate` -> `200 OK` + `connectionId`
- Ca 9: `POST /hub/submissions/negotiate` (sai tuyến) -> `404 Not Found`
Giải thích: File `requests.http` kiểm thử bao phủ toàn bộ các hợp đồng RESTful API và quy trình bắt tay giao thức SignalR WebSocket.

## Vận dụng: Xử lý trạng thái failed khi link repo không hợp lệ (Bài tập 2)
![failed](RealtimeSubmissionSystem/picture/buoc-failed.png)
Thấy: Khi sinh viên nộp bài với link kho mã nguồn không bắt đầu bằng `https://` (ví dụ `git@github.com:...`), máy chủ chuyển trạng thái cuối thành `failed`. Máy khách nhận thông báo SignalR và hiển thị dòng cảnh báo màu đỏ: `!!! CANH BAO: luot nop ... cham LOI (failed)`, đồng thời REST chốt lại trạng thái `failed`.
Giải thích: Hoàn thành bài tập vận dụng mở rộng nghiệp vụ: kiểm tra định dạng URL kho lưu trữ và phản ánh đa trạng thái kết quả chấm bài theo thời gian thực.

## Trả lời 3 câu hỏi đầu giờ (Slide 65)
1. **Máy chủ có thể chủ động báo cho máy khách mà không cần máy khách hỏi không?**
   - **Trả lời:** Có, nếu máy khách mở sẵn một kết nối lâu dài (Persistent Connection) qua WebSocket sử dụng thư viện SignalR. Khi có sự kiện phát sinh, máy chủ chủ động gọi `Clients.Group(...).SendAsync` (hoặc thông qua `IHubContext` khi gửi từ bên ngoài Hub) để đẩy dữ liệu xuống máy khách mà máy khách không cần phải gửi yêu cầu thăm dò định kỳ (polling).
2. **Đã có REST rồi, vì sao còn cần thêm SignalR? Hai thứ chia việc thế nào?**
   - **Trả lời:** REST và SignalR không thay thế nhau mà phối hợp bổ trợ cho nhau:
     - **REST:** Đảm nhận việc tạo và đọc tài nguyên với các mã trạng thái rõ ràng (201 Created, 400 Bad Request, 404 Not Found). REST là **nguồn sự thật** (source of truth) duy nhất của hệ thống.
     - **SignalR:** Đảm nhận việc đẩy các thông báo thay đổi trạng thái phát sinh sau yêu cầu ban đầu (từ `received` sang `processing` và `graded`) tới đúng các máy khách đang quan tâm.
3. **Nếu đứt mạng đúng lúc máy chủ báo "đã chấm xong" (graded) thì sao?**
   - **Trả lời:** Thông điệp đó sẽ bị mất vì SignalR không tự động lưu lại thông điệp để gửi lại. Tuy nhiên, nhờ cơ chế `WithAutomaticReconnect()`, máy khách sẽ tự động kết nối lại khi có mạng với một `ConnectionId` mới, tham gia lại vào nhóm theo dõi và quan trọng nhất là gọi lại REST API `GET /api/submissions/{id}` để đọc lại trạng thái mới nhất. Quy tắc vàng trong thiết kế hệ thống phân tán là: **"Push để nhanh, REST để chắc"**.