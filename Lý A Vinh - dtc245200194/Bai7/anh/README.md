# Thư mục chứa ảnh minh chứng Bài 7 (MSSV: dtc245200194)

Chụp và lưu các ảnh màn hình thật khi chạy với RabbitMQ (`rmq-dtc245200194`) vào thư mục này theo đúng tên:

- `B1.png`: PowerShell chạy `docker run ... --hostname rmq-dtc245200194` + trang Overview RabbitMQ (`rabbit@rmq-dtc245200194`)
- `B2.png`: 4 cửa sổ terminal `PubSubDemo` (`EventPublisher` + `order.*` + `user.*` + `#`)
- `B3.png`: Trang quản trị RabbitMQ -> Exchanges -> `demo.events` -> Bindings (3 dòng)
- `B4.png`: 4 cửa sổ terminal `EduSubmit 7.3` (`Submission.Api`, `Notification.Api`, `Grading.Worker`, `Submission.RealtimeClient`)
- `B5.png`: Trang quản trị RabbitMQ -> tab Connections (`Grading.Worker-dtc245200194`, `Notification.Api-dtc245200194`)
- `B6.png`: VS Code `requests.http` bên trái, phản hồi ca 5 (`200`, `"status":"Graded"`) bên phải
- `PT1.png`: Phá thử PT1 (3 cửa sổ: publisher, `order.*`, `order.#`)
- `PT2a.png`, `PT2b.png`: Phá thử PT2 (tắt `Notification.Api`, gửi ca 3 hai lần -> bật lại)
- `PT3.png`: Phá thử PT3 (sửa tạm routingKey `"submission.grade"`)
- `PT4a.png`, `PT4b.png`: Phá thử PT4 (có chống trùng và comment khối chống trùng)
- `B7.png` *(tùy chọn cộng điểm)*: `Analytics.Worker`
