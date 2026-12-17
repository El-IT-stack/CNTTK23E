# EduSubmit - gRPC cham bai

Project nay hoan thanh phan EduSubmit trong bai giang Bai 5: API JSON ben ngoai goi dich vu cham bai gRPC ben trong. No cung hien thuc BT1 (lich su), BT2 (theo doi bai moi), BT3 (so sanh kich thuoc payload) va BT4 (notification unary + server streaming).

## Kien truc

```text
Submission.GrpcClient --HTTP/JSON--> Submission.GrpcApi --gRPC/Protobuf--> Grading.GrpcService
                                                              |                |
                                                   NotificationService   GradingService
```

- `Grading.GrpcService` nghe tren `http://localhost:5101`, chay `GradingService` va `NotificationService`.
- `Submission.GrpcApi` nghe tren `http://localhost:5000`; API nay nhan JSON, goi grading bang gRPC, roi gui notification sau khi cham xong.
- `Submission.GrpcClient` la console client, gui cac request mau, xem history, doc hai stream va tinh kich thuoc message.
- Du lieu grading/notification duoc luu trong bo nho cua tien trinh grading. Restart service se xoa du lieu.

## Cac buoc trong bai

1. Tao solution voi hai web project va mot console client.
2. Khai bao `grading.proto`, `notification.proto`; server va client cung build tu cac contract nay.
3. `GradeSubmission` tinh diem theo do dai cau tra loi sau khi `Trim`: >=80 ky tu duoc 10 diem, >=40 duoc 8, >=12 duoc 6, con lai duoc 3.
4. API `POST /api/submissions` nhan JSON, tao ID, goi `GradeSubmissionAsync` voi deadline 3 giay va tra JSON. Loi gRPC duoc chuyen thanh HTTP 503.
5. BT1: `GetSubmissionHistory` tra cac bai da cham theo `student_id`.
6. BT2: `WatchSubmissions` stream cac bai moi cho dung `student_id`; cancellation se dong subscription.
7. BT3: client gui thuc te 100 request qua JSON API va 100 request gRPC truc tiep, dem byte request/response da serialize va do thoi gian. So lieu byte la payload ung dung, khong bao gom header/framing mang.
8. BT4: `SendNotification` luu va phat su kien; `WatchNotifications` stream notification theo student. API phat notification sau khi cham thanh cong.

## Build

Mo terminal tai thu muc `EduSubmit`:

```powershell
dotnet restore EduSubmit.slnx
dotnet build EduSubmit.slnx
```

## Chay ung dung

Mo ba terminal tai thu muc `EduSubmit`.

Terminal 1 - grading va notification gRPC:

```powershell
dotnet run --project src/Grading.GrpcService --urls http://localhost:5101
```

Terminal 2 - API cong khai:

```powershell
dotnet run --project src/Submission.GrpcApi --urls http://localhost:5000
```

Terminal 3 - client demo BT1-BT4:

```powershell
dotnet run --project src/Submission.GrpcClient -- http://localhost:5000 http://localhost:5101
```

Client se nop hai bai dau, mo hai stream theo doi SV001, nop them bai de kiem tra stream, lay history bang gRPC va gui 100 request qua moi duong goi de so sanh payload va thoi gian.

## Goi API thu cong

```powershell
Invoke-RestMethod -Method Post -Uri http://localhost:5000/api/submissions -ContentType 'application/json' -Body '{"assignmentId":1,"studentId":"SV001","answerText":"gRPC dung .proto de sinh client stub va server stub."}'
Invoke-RestMethod -Method Get -Uri http://localhost:5000/api/submissions/history/SV001
```

## Luu y

Solution dung `net11.0` de dong bo voi project CalcGrpc co san. Can .NET 11 SDK va ket noi NuGet de restore cac package gRPC.
