# Bai 6 - RabbitMQ Worker

Thu muc bai thuc hanh:

- `src/Submission.Api/`: API nhan bai va gui grading job
- `src/Grading.Worker/`: worker cham bai
- `src/EduSubmit.Contracts/`: message contracts dung chung
- `src/MessageSender/`, `src/TaskProcessor/`, `src/Messaging.Contracts/`: demo TaskQueue
- `compose.yaml`: chay ca hai demo va RabbitMQ bang Docker Compose
- `requests.http`: cac ca POST/GET

## Chay ca hai demo bang Docker

```powershell
# Chay lenh trong thu muc Bai6
docker compose up --build -d
docker compose ps
```

EduSubmit API: `http://localhost:5000`

RabbitMQ Management: `http://localhost:15672` (user `edusubmit`, password `edusubmit-local-only`).
Day la thong tin dang nhap demo, chi dung cho local; cac port duoc bind vao localhost.

TaskQueueProcessor va EduSubmit grading worker cung lang nghe RabbitMQ. Gui 10 message vao TaskQueueDemo:

```powershell
docker compose --profile demo run --rm message-sender 10 "Cham bai" 1
```

Xem log worker va dung stack:

```powershell
docker compose logs -f task-processor
docker compose logs -f grading-worker
docker compose down
```

De chay project tren may khac, copy ca thu muc `Bai6` sang may do va chay `docker compose up --build -d`.
May do can co Docker Engine va Docker Compose phien ban ho tro Compose Specification; Docker se tu tai cac image .NET va RabbitMQ khi build lan dau.

Co the doi tai khoan RabbitMQ bang bien moi truong `RABBITMQ_USER` va `RABBITMQ_PASSWORD` truoc khi chay Compose.

## Ket qua mong doi

- API POST tra `202 Accepted`.
- Worker chi ACK sau khi cham xong.
- Worker tat thi thong diep nam trong queue `edusubmit.grading.jobs`.
- Tat worker giua luc cham thi broker giao lai thong diep.
- Nhieu worker dung hang doi cung chia viec, moi thong diep chi giao cho mot worker.

## BT1 - Priority

- `SubmitAssignmentRequest.Priority` va `GradingJobMessage.Priority`, mac dinh 1.
- Priority nam ngoai khoang 1-3 tra ve 400.
- Worker uu tien 3 cham trong 1 giay; cac muc khac cham theo `GRADING_DELAY_SECONDS`.

## Phá thử

| Thao tac | Du doan | Ket qua | Giai thich |
|---|---|---|---|
| POST thieu answerText | 400, khong vao hang doi | 400 | API kiem tra dau vao truoc khi gui |
| POST priority 9 | 400 | 400 | Chi chap nhan 1-3 |
| POST JSON hong | 400 | 400 | Minimal API tu choi body khong hop le |
| Tat RabbitMQ roi POST | 500/exception | Phu thuoc broker | Khong co broker thi khong gui duoc |
| Tat worker roi POST | 202, Ready tang | 202 | Broker giu thong diep cho den khi worker quay lai |
