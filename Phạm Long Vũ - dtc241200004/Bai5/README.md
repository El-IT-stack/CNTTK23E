# Bài 5: Giao tiếp giữa các dịch vụ với gRPC

- **Sinh viên:** Phạm Long Vũ
- **MSSV:** dtc241200004

---

## 1. Minh chứng chạy được

### Phần 1: `CalcGrpc` (4 phép tính + Server streaming)
- Đã hoàn thành `CalcGrpcService` (cổng `5200`, HTTP/2) và `CalcGrpcClient` (`Add`, `Subtract`, `Multiply`, `Divide`, xử lý `InvalidArgument`, `DeadlineExceeded`, `Cancelled`, và server streaming `MultiplicationTable`).
![CalcGrpc chạy tiến trình 1](CalcGrpc/Anh/Anh1.png)
![CalcGrpc chạy tiến trình 2](CalcGrpc/Anh/Anh2.png)

### Phần 2: `EduSubmit gRPC`
- Đã hoàn thành `Grading.GrpcService` (cổng `5101`), `Submission.GrpcApi` (cổng `5000`), `Submission.GrpcClient`, và BT1 `GetSubmissionHistory`.
![So sánh kích thước JSON và Protobuf](Edusubmit/Anh/DatB.png)

---

## 2. Bảng phá thử (Tiêu chí Phá thử)

| Thao tác | Dự đoán (trước khi chạy) | Kết quả thật | Giải thích |
|---|---|---|---|
| Mở `http://localhost:5200` bằng trình duyệt | Trình duyệt không gọi được gRPC, có thể báo lỗi HTTP 400 hoặc không tải được trang. | Trình duyệt nhận mã `400`: `"HTTP/1.x request ... HTTP/2 only endpoint"`. | Máy chủ gRPC chỉ giao tiếp bằng HTTP/2 + Protobuf; trình duyệt mặc định gửi HTTP/1.1 khi không có TLS. |
| Xóa khối `"Kestrel"` (`"Protocols": "Http2"`) trong `appsettings.json` rồi chạy Client | Kestrel không mở HTTP/2 cho `http://` nên Client không kết nối được gRPC và báo lỗi giao thức. | Client ném `RpcException` với `StatusCode.Internal` (`HTTP_1_1_REQUIRED`). | Chạy `http://` (không TLS) bắt buộc phải cấu hình `"Protocols": "Http2"` cho Kestrel, nếu không Kestrel mặc định dùng HTTP/1.1. |
| Tắt `CalcGrpcService` rồi chạy `CalcGrpcClient` | Client không kết nối được tới cổng `5200` và báo lỗi không thể kết nối. | Client ném `RpcException` với `StatusCode.Unavailable` (`Error connecting to subchannel`). | Máy chủ không chạy/không lắng nghe trên cổng `5200` nên kênh gRPC trả về `Unavailable` (tương đương 503). |
| Đổi số thứ tự trường trong `calculator.proto` phía Client (`a = 2; b = 1`) so với Server (`a = 1; b = 2`) | Chương trình vẫn chạy không báo lỗi biên dịch, nhưng kết quả `Subtract` và `Divide` sẽ bị đảo ngược. | `Subtract(10, 3) = -7` (thay vì `7`), `Divide(100, 4) = 0.04` (thay vì `25`). | Protobuf chỉ gửi **số thứ tự trường** trên dây (không gửi tên trường), nên hai bên hiểu nhầm giá trị `a` và `b` cho nhau. |
| Đổi tên trường trong `calculator.proto` phía Client (`so_thu_nhat = 1; so_thu_hai = 2`), giữ nguyên số thứ tự | Nếu sửa lại tên thuộc tính khi gọi ở Client thì kết quả tính toán vẫn đúng như bình thường. | `Subtract(10, 3) = 7` (đúng kết quả). | Tên trường chỉ dùng để sinh mã C# cục bộ, **không đi trên dây**; miễn giữ đúng số thứ tự trường (`1`, `2`) thì hai bên vẫn hiểu đúng dữ liệu. |
| Tắt `Grading.GrpcService` (cổng 5101) rồi gửi `POST /api/submissions` (cổng 5000) | API cổng 5000 không gọi được dịch vụ chấm và cần trả về lỗi 503 thay vì 500. | API trả về `503`: `"Dich vu cham bai khong phan hoi"` (`gRPC Unavailable`). | `Submission.GrpcApi` bắt `RpcException` từ gRPC và chuyển thành mã HTTP `503 Service Unavailable` cho máy khách. |

---

## 3. Giải thích thiết kế gRPC (Tiêu chí Giải thích)

### 3.1. Năm câu hỏi thiết kế gRPC cho EduSubmit
1. **Ranh giới:** `Submission.GrpcApi` (cửa trước) nhận REST/JSON từ máy khách ngoài rồi gọi nội bộ `Grading.GrpcService` qua gRPC. Vì API cần trả điểm ngay cho sinh viên nên dùng RPC đồng bộ.
2. **Thủ tục:** `GradeSubmission` (unary: 1 yêu cầu → 1 phản hồi) và `GetSubmissionHistory` (unary: lấy danh sách lịch sử chấm của một sinh viên).
3. **Thông điệp:**
   - `GradeSubmissionRequest`: `submission_id = 1`, `assignment_id = 2`, `student_id = 3`, `answer_text = 4`.
   - `GradeSubmissionReply`: `submission_id = 1`, `score = 2`, `feedback = 3`, `grader = 4`.
   - `HistoryRequest` (`student_id = 1`), `HistoryReply` (`student_id = 1`, `repeated GradeRecord records = 2`).
4. **Lỗi và thời gian:** Đặt `deadline` 3 giây cho lời gọi gRPC nội bộ; nếu dịch vụ chấm tắt hoặc quá hạn (`RpcException`), `Submission.GrpcApi` trả mã `503` cho máy khách ngoài (không để `500`). Với `GetSubmissionHistory`, nếu `student_id` rỗng thì ném `StatusCode.InvalidArgument`.
5. **Kết nối:** `GrpcChannel` trỏ tới `http://localhost:5101` (đọc từ khóa `"GradingUrl"` trong `appsettings.json`). Tệp `grading.proto` đặt tại `Grading.GrpcService/Protos/grading.proto`, hai phía client tham chiếu chung tệp này.

### 3.2. Vì sao dùng `GrpcServices="Server"` và `GrpcServices="Client"`?
- Một tệp `.proto` duy nhất là hợp đồng chung cho cả hai phía, giúp đồng bộ kiểu dữ liệu lúc biên dịch.
- `GrpcServices="Server"` (ở `Grading.GrpcService`) sinh ra lớp cơ sở `GradingService.GradingServiceBase` để máy chủ **kế thừa** và `override` nghiệp vụ chấm điểm.
- `GrpcServices="Client"` (ở `Submission.GrpcApi` và `Submission.GrpcClient`) sinh ra lớp stub `GradingService.GradingServiceClient` để máy khách **gọi hàm từ xa** như gọi hàm cục bộ.

### 3.3. Bảng so sánh kích thước JSON (REST) và Protobuf (gRPC)

| Nội dung đo | REST / JSON | gRPC / Protobuf (gồm 5 byte khung) | Ghi chú |
|---|---:|---:|---|
| 1 yêu cầu (`GradeSubmissionRequest`) | 134 B | 79 B (~59%) | Protobuf nhỏ hơn rõ rệt |
| 1 phản hồi (`GradeSubmissionReply`) | 127 B | 84 B (~66%) | Protobuf nhỏ hơn rõ rệt |
| Tổng 1 cặp yêu cầu + phản hồi | 261 B | 163 B (~62%) | Tiết kiệm ~38% dung lượng nội dung |

**Giải thích:** JSON phải gửi đầy đủ tên trường dạng văn bản (`"submissionId"`, `"assignmentId"`, `"studentId"`, `"answerText"`) trong mỗi gói tin. Ngược lại, Protobuf mã hóa nhị phân và **chỉ gửi số thứ tự trường** (`1`, `2`, `3`, `4`) kèm giá trị, nên kích thước gói tin gọn hơn đáng kể.

### 3.4. Phân biệt API hướng máy khách (cửa trước) và API nội bộ (cửa sau)
- **API hướng máy khách (`Submission.GrpcApi`, cổng `5000`):** Dùng **REST + JSON** qua HTTP/1.1 hoặc HTTP/2. Dễ dùng từ trình duyệt, ứng dụng di động, PowerShell, `requests.http`, dễ đọc và gỡ lỗi.
- **API nội bộ (`Grading.GrpcService`, cổng `5101`):** Dùng **gRPC (HTTP/2 + Protobuf)**. Nằm phía sau tường lửa, không phục vụ trình duyệt trực tiếp; ưu tiên hiệu năng, dữ liệu nhị phân gọn nhẹ và hợp đồng `.proto` chặt chẽ lúc biên dịch.
