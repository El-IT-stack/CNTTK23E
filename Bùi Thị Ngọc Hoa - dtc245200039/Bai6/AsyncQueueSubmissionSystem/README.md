## E1: Tạo solution AsyncQueueSubmissionSystem
![Minh chứng E1](images/e1-tao-solution.png)

## Bước 1: EduSubmit.Contracts – tên hàng đợi và bốn record (`Messages.cs`)
![Minh chứng Bước 1](images/b1-contracts.png)

## Bước 2: Submission.Api – POST /api/submissions trả 202 Accepted (Mã nguồn 6.11, phần 1)
![Minh chứng Bước 2](images/b2-submission-api.png)

## Bước 3: RabbitMqPublisher – gom phần gửi thông điệp vào một lớp đăng ký DI (Mã nguồn 6.11, phần 2)
![Minh chứng Bước 3](images/b3-rabbitmq-publisher.png)

## Bước 4–5: Grading.Worker chấm bài – 4 việc tồn đọng được chấm lần lượt, mỗi việc 2 giây
![Minh chứng Bước 5](images/b5-worker-cham-bai.png)
