# Ảnh minh chứng Bài 6

Hoàng Tiến Anh — dtc235200025.

Tám ảnh toàn màn hình của terminal chạy thật cạnh RabbitMQ Management, viền cửa sổ vuông.
Mỗi PNG dưới 1 MB, hiện thao tác, kết quả, đường dẫn có MSSV và `git rev-parse --short HEAD`.

| Ảnh | Nội dung |
|---|---|
| CD1.png | Build hai solution, MessageSender và TaskProcessor |
| CD2.png | API 202, Grading.Worker Da cham, ACK và Queues 0/0 |
| PT1.png | Thiếu answerText: 202, worker lỗi, Unacked=1 (chế độ thí nghiệm) |
| PT2.png | Tắt broker: 500 và BrokerUnreachableException (chế độ thí nghiệm) |
| PT3a.png | W1 đang chấm: Unacked=1 |
| PT3b.png | Kill W1: Ready=1; W2 nhận GIAO LAI, chấm và ACK |
| PT4a.png | Worker tắt, ba POST 202: Ready=3 |
| PT4b.png | Bật worker, chấm đủ ba bài: Ready=0, Unacked=0 |

Các ảnh được nhúng trực tiếp vào bảng trong [README](../README.md).
Đối chiếu [log và kết quả chạy thật](../evidence/resubmission/results.json).
