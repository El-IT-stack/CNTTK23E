# Bai 6 - Phan 3: EduSubmit

## Ba cau giai thich

1. `Submission.Api` chi tiep nhan JSON, publish `SubmissionJob` vao RabbitMQ va tra `202 Accepted`; API khong cho qua trinh cham bai ket thuc moi tra response.
2. `Grading.Worker` dung queue ben vung, `prefetch=1` va `autoAck=false`; `Ready` la message dang cho, `Unacked` la message da giao nhung chua ACK, va worker chi ACK sau khi da cham xong va phat `GradingResult`.
3. Nhieu worker co the cung doc mot queue de chia tai, moi message chi vao mot worker; neu co `Notification.Worker` can nhan moi su kien thi can exchange va queue rieng cho no de nhan mot ban sao cua moi su kien.

## Ba project cua EduSubmit

```text
EduSubmit/
|-- src/EduSubmit.Contracts/Messages.cs  # tep hop dong dung chung, khong phai project
|-- src/Submission.Api/
`-- src/Grading.Worker/
```

Hai project cua Phan 2 nam tai `../TaskQueueDemo/src/MessageSender` va `../TaskQueueDemo/src/TaskProcessor`.

Solution giu ten theo bai giang: `AsyncQueueSubmissionSystem.slnx`.

## Chay RabbitMQ

```powershell
docker start rabbitmq
Test-NetConnection localhost -Port 5672
```

## Build va chay EduSubmit

Chay trong thu muc `Bai6/EduSubmit`:

```powershell
dotnet build .\AsyncQueueSubmissionSystem.slnx
```

Terminal 1:

```powershell
dotnet run --project .\src\Grading.Worker
```

Terminal 2:

```powershell
dotnet run --project .\src\Submission.Api --urls http://localhost:5000
```

Mo `requests.http` bang REST Client. POST hop le tra `202 Accepted`; sau khoang hai giay, GET lai submission se co `status: graded`, `score` va `feedback`.

## Thu dung bon ca pha thu

Mo RabbitMQ Management tai `http://localhost:15672/#/queues`, dang nhap `guest/guest`, chon queue `edusubmit.grading` va theo doi `Ready`/`Unacked`. Truoc moi anh, tai terminal co duong dan `Phạm Văn Dương - dtc245200859/Bai6`, chay `git rev-parse --short HEAD`.

1. PT1: giu API va worker dang chay, gui request PT1 thieu `answerText`. API tra 202; worker ghi loi va message giu `Unacked`. De don ca thu nghiem, dung worker bang Ctrl+C, sau do chay `docker exec rabbitmq rabbitmqctl purge_queue edusubmit.grading` khi message da ve `Ready`. Khoi dong lai worker.
2. PT2: dung API va worker, `docker stop rabbitmq`; khoi dong lai API khi broker dang tat roi gui request PT2. API tra 500. Sau khi chup anh, `docker start rabbitmq`, khoi dong lai API va worker.
3. PT3a/b: gui PT3a khi worker dang chay; dung worker bang Ctrl+C trong khi no dang cham va `Unacked=1`. RabbitMQ se requeue ve `Ready=1`. Bat lai worker, cho ACK va GET theo `submissionId` cua PT3a de thay `graded`.
4. PT4a/b: dung worker, gui ba request PT4a trong `requests.http` va quan sat `Ready=3`. Bat lai worker, theo doi log ACK va queue `Ready` giam ve 0.

Khong purge queue khi con bai hop le can duoc cham. Neu queue da co message tu cac lan thu truoc, ghi lai so `Ready` ban dau va doi chieu muc tang/giam tuong ung.

## Bang pha thu va anh minh chung

Moi request trong `requests.http` deu co dong `# Mong doi: ...`. Moi anh phai cho thay thao tac, ket qua, duong dan co MSSV va dong lenh `git rev-parse --short HEAD`; PNG/JPG khong qua 1 MB.

| Ma | Ca pha thu | Ket qua mong doi | Anh |
| --- | --- | --- | --- |
| PT1 | Thieu answerText, quan sat worker va queue | API 202, worker loi, Unacked | ![PT1](../anh/PT1.png) |
| PT2 | Tat RabbitMQ roi POST | HTTP 500 | ![PT2](../anh/PT2.png) |
| PT3a | Tat worker giua luc cham | Unacked 1 sang Ready 1 | ![PT3a](../anh/PT3a.png) |
| PT3b | Bat worker lai | Ready giam, GET graded | ![PT3b](../anh/PT3b.png) |
| PT4a | Tat worker, nop ba bai | Ready tang len 3 | ![PT4a](../anh/PT4a.png) |
| PT4b | Bat lai worker | Ready giam ve 0 | ![PT4b](../anh/PT4b.png) |

## Kiem tra Git

```powershell
git rev-parse --short HEAD
git status --short
```
