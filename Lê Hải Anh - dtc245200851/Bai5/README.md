# Bài 5 — gRPC

Lê Hải Anh — dtc245200851

## Chạy CalcGrpc

Trong thư mục Bai5, mở hai terminal. Giữ server chạy khi gọi client.

```powershell
dotnet run --project CalcGrpc/src/CalcGrpcService --urls http://localhost:5200
dotnet run --project CalcGrpc/src/CalcGrpcClient -- http://localhost:5200
```

Đã kiểm tra bốn phép tính, chia 0 InvalidArgument, deadline quá khứ DeadlineExceeded, hủy Cancelled. Bảng 7 nhận đủ 10 dòng. Bảng 9 với deadline 700 ms và delay 200 ms nhận 4 dòng rồi DeadlineExceeded. Số dòng trước deadline có thể thay đổi theo lịch chạy thực tế.

## Chạy EduSubmit gRPC

Trong thư mục Bai5, mở terminal 1 chạy dịch vụ chấm, terminal 2 chạy REST API. Hai terminal này giữ chạy.

```powershell
dotnet run --project GrpcSubmissionSystem/src/Grading.GrpcService --urls http://localhost:5101
dotnet run --project GrpcSubmissionSystem/src/Submission.GrpcApi --urls http://localhost:5000
```

Terminal 3 gửi bài bằng REST.

```powershell
Invoke-RestMethod -Method Post -Uri http://localhost:5000/api/submissions -ContentType "application/json" -Body '{"assignmentId":1,"studentId":"SV001","answerText":"gRPC dung hop dong .proto de tao client stub va server stub."}'
```

Kết quả điểm 8 và grader Grading.GrpcService, server chấm in [Grading]. Bài có dưới 12 ký tự được 3, từ 12 được 6, từ 40 được 8, từ 80 được 10 sau Trim.

Chạy client gọi gRPC trực tiếp và đo kích thước. Sau đó đọc lịch sử bằng BT1.

```powershell
dotnet run --project GrpcSubmissionSystem/src/Submission.GrpcClient -- http://localhost:5101 SV001
dotnet run --project GrpcSubmissionSystem/src/Submission.GrpcClient -- http://localhost:5101 SV001 history
```

Client history chỉ đọc lịch sử, không tạo thêm bài. Lịch sử trong bộ nhớ, mất khi khởi động lại dịch vụ. API dùng Interlocked tạo id tăng dần từ 1001 cho các yêu cầu REST trong cùng tiến trình. Client trực tiếp dùng id 1001 theo ví dụ PDF. GetSubmissionHistory giữ đúng package, tên thủ tục và số thứ tự trường của BT1. GradeStore singleton khóa khi ghi/đọc, trả bản sao để các RPC đồng thời không sửa lẫn dữ liệu.

## Hợp đồng và năm câu hỏi thiết kế

1. Ranh giới — REST client gọi Submission.GrpcApi cổng 5000. API gọi dịch vụ nội bộ Grading.GrpcService cổng 5101 và chờ kết quả.
2. Thủ tục — GradeSubmission unary trả điểm, GetSubmissionHistory unary trả danh sách repeated. CalcGrpc có bốn unary và một server streaming.
3. Thông điệp — GradeSubmissionRequest có submission_id 1, assignment_id 2, student_id 3, answer_text 4. Reply có submission_id 1, score 2, feedback 3, grader 4. Giữ số thứ tự khi nâng cấp hợp đồng.
4. Lỗi và thời gian — dữ liệu sai InvalidArgument. REST kiểm tra thiếu answerText trả 400, sửa lỗi null của giáo trình. RPC nội bộ có deadline 3 giây và truyền CancellationToken của HTTP request. RpcException được ánh xạ thành REST 503 như slide.
5. Kết nối — GrpcChannel singleton dùng lại HTTP/2, URL lấy từ GradingUrl. Một tệp grading.proto ở server được hai project phía gọi tham chiếu. Server sinh lớp cơ sở bằng GrpcServices=Server, API và client sinh stub bằng GrpcServices=Client.

REST nhận JSON, đổi sang message Protobuf, stub gửi gRPC, dịch vụ trả reply, API đổi về JSON. API biên phục vụ công cụ HTTP và ứng dụng ngoài. Dịch vụ nội bộ cấu hình Http2 vì chạy không TLS. Trình duyệt HTTP/1.1 nhận 400 ở endpoint HTTP/2. RPC có thể lỗi mạng, quá hạn và hủy dù trông như lời gọi hàm.

## Số đo thực tế

Đo cùng một message với SV001 bằng UTF-8 JSON camelCase và CalculateSize() + 5 byte khung gRPC cho mỗi message.

| Nội dung | JSON | Protobuf + khung |
|---|---|---|
| Yêu cầu | 134 B | 79 B |
| Phản hồi | 127 B | 84 B |
| Tổng | 261 B | 163 B |

Protobuf bằng khoảng 62,45% tổng JSON, giảm khoảng 37,55%. Đây là kích thước nội dung và khung message gRPC, chưa đo HTTP headers, TLS hoặc toàn bộ byte trên socket. Protobuf dùng field number thay tên trường nên gọn hơn. Kết quả này chưa kết luận tốc độ qua mạng.

## requests.http

GrpcSubmissionSystem/requests.http có 8 ca. Mở bằng REST Client trong VS Code. Mã mong đợi lần lượt 200, 200, 200, 400, 400, 503, 415, 405. Ca 6 cần Ctrl+C dừng riêng Grading.GrpcService, giữ API chạy rồi gửi request. Sau đó chạy lại dịch vụ chấm.

## Bảng phá thử

Các dự đoán được đặt trước trong chương trình kiểm tra, kết quả ghi sau khi chạy thật.

| Thao tác | Dự đoán | Kết quả thật | Giải thích |
|---|---|---|---|
| Thiếu answerText | 400 | 400 | API đã kiểm tra null trước tạo message |
| JSON hỏng | 400 | 400 | HTTP binding thất bại |
| Content-Type text/plain | 415 | 415 | Endpoint nhận JSON |
| GET /api/submissions | 405 | 405 | Chỉ khai báo POST |
| HTTP/1.1 tới 5101 | 400 | 400 | Endpoint chỉ nhận HTTP/2 |
| Tắt dịch vụ chấm | 503 | 503 | API bắt RpcException khi không kết nối được |
| GradingUrl cổng 5999 | 503 | 503 | Sai địa chỉ nội bộ |
| Lịch sử student_id rỗng | InvalidArgument | InvalidArgument | Dịch vụ kiểm tra dữ liệu |

## Chụp ảnh minh chứng

Chụp lệnh và kết quả rõ chữ. Lưu trong anh/ và chèn vào README sau khi có ảnh thật.

- calc-unary-loi.png — bốn phép và ba mã lỗi.
- calc-streaming.png — bảng 7 đủ 10 dòng, bảng 9 bị deadline cắt.
- edusubmit-rest.png — lệnh POST, điểm, grader và log server chấm.
- edusubmit-grpc.png — client trực tiếp, số đo và lịch sử.
- edusubmit-http.png — phản hồi requests.http.

## Kiểm tra build và chạy thực tế

```powershell
dotnet build CalcGrpc/CalcGrpc.slnx --tl:off
dotnet build GrpcSubmissionSystem/GrpcSubmissionSystem.slnx --tl:off
```

EduSubmit build 3 project với 0 warning, 0 lỗi. Không tìm thấy bộ KichBanTest.cs của lớp trên máy nên kiểm tra bằng các tiến trình server/client và HTTP thực tế. Nhật ký kết quả như sau.

```text
REST 200; thresholds after Trim 2/12/39/40/79/80 -> 3/6/6/8/8/10: PASS
Missing answerText 400; malformed JSON 400; text/plain 415; GET submissions 405: PASS
gRPC truc tiep: bai 1001, 8 diem, Grading.GrpcService
Bai nop co cau tra loi ro rang, du thong tin chinh.
Yeu cau: JSON 134 byte | Protobuf + khung 79 byte
Phan hoi: JSON 127 byte | Protobuf + khung 84 byte
Tong: JSON 261 byte | Protobuf + khung 163 byte
Protobuf yeu cau (hex): 08E90710011A055356303031223C675250432064756E6720686F7020646F6E67202E70726F746F2064652074616F20636C69656E7420737475622076612073657276657220737475622E
GetSubmissionHistory(SV001): 7 bai

History isolation and empty student InvalidArgument: PASS
HTTP/1.1 to gRPC endpoint returns 400: PASS
Grading stopped -> REST 503: PASS
Wrong GradingUrl -> REST 503: PASS
```
