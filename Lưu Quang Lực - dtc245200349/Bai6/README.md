# Bài 6 — Lưu Quang Lực • dtc245200349

Dự đoán TaskQueueDemo: JSON hỏng bị loại, lỗi tạm giao lại, tên queue sai tạo queue riêng, durable sai trả 406.
Dự đoán EduSubmit: thiếu answerText, JSON hỏng và priority 9 trả 400, ID lạ trả 404, broker tắt trả 503. Worker chết trước ack thì bài quay lại Ready. Notification dùng chung queue sẽ lấy một phần bài.
