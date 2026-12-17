# Ảnh thực hành Bài 6

**Đàm Văn Việt — dtc245200682** · 17/12/2026

Ảnh RabbitMQ được chụp trực tiếp trên trang quản trị. Các ảnh build, HTTP và worker là bản xem log/kết quả đã lưu trong thư mục evidence. Có thể mở file HTML cùng tên để đọc rõ hơn.

| Nội dung | Ảnh |
|---|---|
| Docker hoạt động | [Hello from Docker](evidence/docker-hoat-dong.png) |
| Đăng nhập RabbitMQ | [Trang quản trị](evidence/rabbitmq-quan-tri.png) |
| Build TaskQueueDemo | [Build thành công](evidence/build-taskqueue.png) |
| Gửi năm việc khi chưa có worker | [Ready 5, Unacked 0](evidence/task-ready5.png) |
| Hai worker nhận việc, ACK và NACK | [Log hai worker](evidence/task-worker-ack-nack.png) |
| TaskQueueDemo xử lý hết việc | [Queue về 0](evidence/task-queue-da-xu-ly.png) |
| Ba việc priority 3, mỗi việc khoảng một giây | [Log có thời gian](evidence/task-priority3.png) |
| Build EduSubmit | [Build thành công](evidence/build-edusubmit.png) |
| Nộp bốn bài khi worker chưa chạy | [Bốn phản hồi 202](evidence/nop-bai-202.png), [Ready 4](evidence/bon-bai-dang-cho.png) |
| Worker chấm đủ bốn bài | [Log chấm bài](evidence/cham-xong-bon-bai.png), [queue về 0](evidence/queue-sau-khi-cham.png) |
| Tắt worker rồi nộp ba bài | [Ready 3](evidence/edusubmit-ready3.png) |
| BT1 kiểm tra Priority và đầu vào | [202 và 400](evidence/bt1-kiem-tra-dau-vao.png) |
| BT2 ba worker chia mười bài | [Kết quả W1/W2/W3](evidence/bt2-ba-worker.png) |
| BT3 ngắt worker trước ACK | [Unacked 1 trước ngắt](evidence/bt3-before-kill.png), [Ready 1 sau ngắt](evidence/bt3-after-kill.png), [log giao lại](evidence/bt3-giao-lai.png) |
| BT4 Notification cùng queue | [Kết quả chia việc](evidence/bt4-chung-hang-doi.png) |
| Tổng kết | [Nội dung đã thử](evidence/tong-ket-thuc-hanh.png) |

## Build chương trình

![Build TaskQueueDemo](evidence/build-taskqueue.png)
![Build EduSubmit](evidence/build-edusubmit.png)

## Gửi việc và xử lý Priority

![Năm việc đang chờ](evidence/task-ready5.png)
![Priority 3](evidence/task-priority3.png)

## Nhận bài và chấm nền

![Bốn phản hồi 202](evidence/nop-bai-202.png)
![Bốn bài đang chờ](evidence/bon-bai-dang-cho.png)
![Worker chấm đủ bốn bài](evidence/cham-xong-bon-bai.png)
![Queue sau khi chấm](evidence/queue-sau-khi-cham.png)

## Thử giao lại khi worker tắt

![Trước ngắt](evidence/bt3-before-kill.png)
![Sau ngắt](evidence/bt3-after-kill.png)

Mỗi nhóm ảnh có thể thuộc một lượt chạy riêng. Store API dùng bộ nhớ nên mã bài bắt đầu lại khi khởi động lại API; không cộng các lượt thử thành cùng một tập bài nộp.

## Chụp lại ảnh

Build hai solution, bật RabbitMQ, đóng các API/worker đang chạy và để queue rỗng. Chạy lần lượt:

```powershell
python -m pip install playwright
python verify.py
python verify-broker.py
docker run --rm hello-world *> evidence/docker-hello-world.log
python capture-evidence.py
```

Script chụp ảnh dùng Microsoft Edge trên Windows. Không chạy song song các script vì chúng dùng chung queue và cổng 5000.
