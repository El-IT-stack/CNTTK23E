# Bai 5 - Giao tiep giua cac dich vu voi gRPC

- Sinh vien: Pham Bao Lam | MSSV: dtc245200287 | Lop: CNTTK23E
- Mon hoc: Phat trien ung dung phan tan (Giang vien: TS. Duong Thu May)

## 1. Cau truc thu muc Bai 5
- `CalcGrpc/`: `CalcGrpcService` (cong `5200`, unary + server streaming `MultiplicationTable`) va `CalcGrpcClient`.
- `GrpcSubmissionSystem/`: `Grading.GrpcService` (cong `5101`, `GradeSubmission` + `GetSubmissionHistory`), `Submission.GrpcApi` (cong `5000`, REST `POST /api/submissions` goi gRPC), `Submission.GrpcClient`, va `requests.http`.

## 2. 5 cau hoi thiet ke gRPC cho EduSubmit
1. **Ranh gioi:** `Submission.GrpcApi` (API bien, nhan REST/JSON) goi sang dich vu noi bo `Grading.GrpcService` qua gRPC/Protobuf; can doi diem de tra ngay cho sinh vien nen dung RPC dong bo (`await ...Async`).
2. **Thu tuc:** `GradeSubmission` (unary) cham bai va tra diem/nhan xet; `GetSubmissionHistory` (unary) tra danh sach bai da cham theo `student_id`.
3. **Thong diep:**
   - `GradeSubmissionRequest`: `submission_id = 1`, `assignment_id = 2`, `student_id = 3`, `answer_text = 4`.
   - `GradeSubmissionReply`: `submission_id = 1`, `score = 2`, `feedback = 3`, `grader = 4`.
   - `HistoryRequest`: `student_id = 1`.
   - `GradeRecord`: `submission_id = 1`, `assignment_id = 2`, `student_id = 3`, `score = 4`, `feedback = 5`, `graded_at = 6`.
   - `HistoryReply`: `student_id = 1`, `records = 2`.
4. **Loi va thoi gian:** Dat `deadline` 3 giay cho `GradeSubmissionAsync`; du lieu thieu/sai tra `400` (REST) hoac `RpcException(StatusCode.InvalidArgument)` (gRPC); dich vu cham tat hoac qua han thi API tra `503 Service Unavailable`.
5. **Ket noi:** `Grading.GrpcService` nghe o `http://localhost:5101` (Kestrel `Http2`); `Submission.GrpcApi` doc `GradingUrl` tu `appsettings.json`, dang ky `GrpcChannel` va `GradingServiceClient` dang `Singleton` trong DI; file `Protos/grading.proto` nam tai `Grading.GrpcService` va duoc sinh ma cho ca 2 phia.

## 3. GrpcServices="Server" / "Client", API ngoai / trong va so sanh JSON vs Protobuf
- `GrpcServices="Server"` sinh lop co so `GradingServiceBase` de server ke thua va override thu tuc; `GrpcServices="Client"` sinh `GradingServiceClient` de client goi ham qua channel.
- REST/GraphQL phu hop o bien ngoai (trinh duyet, mobile, de doc/go loi JSON); gRPC phu hop o noi bo giua cac dich vu (HTTP/2 da luong, Protobuf gon, kiem tra kieu luc bien dich, ho tro streaming).

| Muc do | REST / JSON | gRPC / Protobuf | Nhan xet |
| --- | --- | --- | --- |
| 1 yeu cau mau (`answerText` ~62 ky tu) | ~134 byte | ~79 byte (gom 5 byte khung) | Protobuf gon hon do khong gui ten truong |
| 100 lan goi (tham chieu bai giang) | 53 584 byte | 43 500 byte (~81%) | Co header HTTP/2 va khung nhung van gon hon |
| Toc do cung may (localhost) | Tuong duong / dao dong | Khong han nhanh hon tren goi nho local | Loi the ro hon qua mang that, goi lon/song song/stream |

## 4. Bang pha thu

| Thao tac | Du doan | Ket qua that | Giai thich |
| --- | --- | --- | --- |
| Tat `Grading.GrpcService` (cong `5101`) roi `POST /api/submissions` | API tra `503` va thong bao loi gRPC | `503` voi `gRPC Unavailable` | `Submission.GrpcApi` bat `RpcException` va quy ve `503` |
| Gui `POST /api/submissions` thieu `answerText` | Tra `400 Bad Request` (khong sap `500`) | `400 Bad Request` (`Thieu studentId hoac answerText.`) | Kiem tra `request.AnswerText is null` truoc khi tao `GradeSubmissionRequest` |
| Mo `http://localhost:5101` bang trinh duyet (HTTP/1.1) | Bi tu choi vi endpoint chi nhan HTTP/2 | `400` (`HTTP/1.x request sent to an HTTP/2 only endpoint`) | Kestrel duoc cau hinh `Protocols: "Http2"` cho gRPC |
| Doi ten rpc hoac sai chu ky method trong C# | Loi ngay luc `dotnet build` | Loi bien dich (khong co phuong thuc phu hop de `override`) | Hop dong `.proto` kiem tra kieu va chu ky luc build |
