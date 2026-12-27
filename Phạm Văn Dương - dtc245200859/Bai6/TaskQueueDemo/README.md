# Bai 6 - Phan 2: TaskQueueDemo

TaskQueueDemo dung hai project theo bai giang:

- `MessageSender`: console producer mo connection/channel, khai bao queue ben vung va gui thong diep JSON persistent.
- `TaskProcessor`: Worker Service consumer dung `autoAck=false`, `prefetch=1` va chi ACK sau khi xu ly xong.

## Chay RabbitMQ

```powershell
docker start rabbitmq
Test-NetConnection localhost -Port 5672
```

Neu container chua ton tai:

```powershell
docker run -d --hostname rabbit --name rabbitmq `
  -p 5672:5672 -p 15672:15672 `
  rabbitmq:3-management
```

## Build

Chay trong thu muc `Bai6/TaskQueueDemo`:

```powershell
dotnet build .\TaskQueueDemo.slnx
```

## Chay thu

Terminal 1 - Worker:

```powershell
dotnet run --project .\src\TaskProcessor
```

Terminal 2 - Producer:

```powershell
dotnet run --project .\src\MessageSender -- 5
```

Quan sat RabbitMQ Management: `Ready` la so message dang nam cho trong queue; `Unacked` la message da giao cho consumer nhung consumer chua ACK. Khi `TaskProcessor` xu ly xong, `Unacked` giam va message bi xoa khoi queue.

## Co che RabbitMQ

- Queue `task_queue` co `durable=true`; message co `Persistent=true` va `ContentType=application/json`.
- Consumer dung `BasicQosAsync(0, 1, false)` de moi worker chi nhan mot message chua hoan tat.
- Consumer dung `BasicConsumeAsync(..., autoAck: false, ...)`, goi `BasicAckAsync` sau `Task.Delay` xu ly xong, va `BasicNackAsync(..., requeue: true)` neu gap loi.
- Co the chay nhieu instance `TaskProcessor` cung doc `task_queue`; RabbitMQ se phan phoi moi message cho mot worker va `prefetch=1` giup phan phoi cong bang.
- Neu co `Notification.Worker` can nhan moi su kien, khong cho hai loai worker dung chung mot queue; hay publish qua exchange va tao queue rieng cho Notification.Worker de moi queue nhan mot ban sao su kien.
