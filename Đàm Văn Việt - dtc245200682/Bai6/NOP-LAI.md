# Đối chiếu thông báo nộp lại 17/12/2026

Hạn nộp lại: 21:00 ngày 17/12/2026 (giờ Việt Nam).

- Chạy được: 4 điểm; phá thử có ảnh: 2; giải thích: 2; requests.http: 1; Git và PR: 1.
- Giữ TaskQueueDemo (MessageSender, TaskProcessor) và AsyncQueueSubmissionSystem (Submission.Api, Grading.Worker); Notification.Worker phục vụ thí nghiệm chung queue, hai project Contracts là thư viện dùng chung.
- Chạy lại các ca thật bằng verify.py và verify-broker.py. Không dùng kết quả cũ thay kết quả lần nộp lại.
- Bộ ảnh trong anh/: CD1 gửi/nhận; CD2 API/chấm nền; PT1 đầu vào; PT2 ba worker; PT3a/b ngắt trước ACK/giao lại; PT4a/b hai consumer chung queue.
- Ảnh là trang xem log thực tế, ghi rõ lệnh, thư mục có MSSV và kết quả git rev-parse --short HEAD; không dựng giao diện terminal.
- PR cũ #287 đã được merge trên repo lớp; không thể đóng lại PR đã merge. Mở PR mới theo thông báo.
