# TaskQueueDemo - RabbitMQ va Worker Service (Phan 1-2)

Bo thuc hanh dung RabbitMQ lam message broker. `MessageSender` gui JSON vao queue durable `demo.task.queue`; `TaskProcessor` nhan viec theo kieu push va chi ACK sau khi xu ly xong. Phan EduSubmit va API tra 202 (Phan 3) khong duoc thuc hien theo pham vi bai nay.

## Yeu cau

- .NET 10 SDK
- Docker Desktop dang chay
- RabbitMQ.Client 7.2.2 (NuGet restore khi build lan dau)

## Chay RabbitMQ

Mo terminal thu nhat:

```powershell
docker run --name edusubmit-rabbitmq --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management
```

Trang quan tri: <http://localhost:15672> (tai khoan `guest`, mat khau `guest`). Xem tab `Queues` de theo doi `Ready` va `Unacked`.

## Build va chay demo

Tu thu muc `TaskQueueDemo`:

```powershell
dotnet build TaskQueueDemo.slnx
dotnet run --project src/MessageSender -- 5
```

Gui 5 viec khi chua co worker; trang `Queues` hien `demo.task.queue` voi `Ready = 5`, `Unacked = 0`.

Mo terminal thu hai de chay worker:

```powershell
dotnet run --project src/TaskProcessor
```

Worker gia lap cham 2 giay moi viec roi ACK. Khi xu ly xong, `Ready = 0`, `Unacked = 0`.

Mo them hai terminal va chay `dotnet run --project src/TaskProcessor -- --Worker:Name=W2` va `dotnet run --project src/TaskProcessor -- --Worker:Name=W3` de xem competing consumers. Moi thong diep duoc giao cho mot worker; `PrefetchCount = 1` giup chia viec theo worker dang ranh.

## Bai tap uu tien va ACK/NACK

```powershell
# Priority 3: worker xu ly trong 1 giay
dotnet run --project src/MessageSender -- 3 gap 3

# Gia lap loi tam thoi mot lan; worker nack/requeue, sau do xu ly lai
dotnet run --project src/MessageSender -- 1 tam-thoi

# Gui JSON hong; worker nack, khong dua lai queue
dotnet run --project src/MessageSender -- hong
```

`Priority` nam trong hop dong thong diep; muc 3 duoc worker xu ly nhanh hon. Day la uu tien o logic worker, chua bat RabbitMQ priority queue (`x-max-priority`).

## Giai thich luong

1. Sender mo connection/channel va khai bao queue durable.
2. Sender serialize `TaskMessage` thanh JSON UTF-8, publish qua default exchange (`exchange = ""`, routing key la ten queue), dat `Persistent = true`.
3. Worker Service duy tri mot connection, khai bao cung queue va bat consumer voi `autoAck = false`.
4. Xu ly thanh cong thi ACK; loi tam thoi thi NACK `requeue = true`; JSON hong thi NACK `requeue = false`.
5. Queue giu viec khi chua co worker; broker co the giao lai thong diep chua ACK neu worker mat ket noi.

## Bang pha thu

| Thao tac | Du doan | Ket qua mong doi | Giai thich |
|---|---|---|---|
| Tat worker khi `Unacked = 1` | Viec mat | Viec tro lai `Ready` | `autoAck = false`, broker doi ACK |
| Gui JSON hong (`hong`) | Worker dung | NACK `requeue = false`, worker tiep tuc nghe | Thong diep loi bi loai khoi queue |
| Gui `tam-thoi` | Viec bi xoa | NACK `requeue = true`, sau do duoc xu ly lai | Loi tam thoi duoc thu lai mot lan |
| Khai bao cung queue voi `durable = false` | Khong doi gi | Broker tu choi `PRECONDITION_FAILED` | Ten queue phai dung cung tham so |
| Tat RabbitMQ roi gui | Sender van thanh cong | Bao loi ket noi (`BrokerUnreachableException`) | Producer can broker de publish |

## Gioi han demo

- Trang thai viec chi hien qua RabbitMQ Management; chua co API tra 202 hay luu ket qua cham.
- `requeue = true` khong gioi han so lan trong he thong that; can retry limit/dead-letter queue de tranh vong lap.
- Queue va message persistent giup broker khoi dong lai van con viec, nhung production con can publisher confirms va chinh sach retry.
