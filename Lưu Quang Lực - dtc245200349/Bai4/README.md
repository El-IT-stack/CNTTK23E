# Bài 4 - REST và GraphQL

**Lưu Quang Lực - dtc245200349** · .NET SDK 10 · thực hiện ngày 02/12/2026.

## Hai phần thực hành

| Phần | Nội dung | Hướng dẫn |
|---|---|---|
| BookGraphql | 5 sách, chọn trường, validation, 3 truy vấn HttpClient | [README](BookGraphql/README.md) |
| EduSubmit | 3 bài tập, submissionCount, maxPoints, so sánh REST/GraphQL | [README](EduSubmit/README.md) |

Mở thư mục này trong VS Code. Nhấn `Chay-BookGraphql.cmd` hoặc `Chay-EduSubmit.cmd` để build rồi mở máy chủ và máy khách; không cần Docker hay database. Đóng terminal máy chủ để dừng. Hai phần có thể chạy đồng thời trên cổng 5200 và 5000.

## Đối chiếu yêu cầu

- Hai solution, mỗi solution có API và console client, build 0 lỗi.
- BookGraphql: 3 truy vấn, 11 ca requests.http, bảng 5 ca phá thử và lỗi mạng, 3 câu PI 4.2 chuẩn bị để viết tay.
- EduSubmit: 3 truy vấn, 15 ca requests.http, bảng đủ 8 ca phá thử, resolver submissionCount và BT1 maxPoints.
- Đo byte thực tế và 10 lần gọi REST/GraphQL; lưu log đầy đủ trong `evidence/`.
- 7 commit B1-B7 và commit B8 sau khi chạy kiểm tra, không đưa bin/obj vào Git.
- Phần **viết tay PI 4.2** cần sinh viên tự thực hiện, ảnh chưa được cung cấp. Giờ nộp theo ảnh: BookGraphql trước 12h, EduSubmit trước 21h; ảnh không ghi ngày nên không tự kết luận đã đúng hạn.

## Kiểm chứng tự động

```powershell
dotnet build BookGraphql/BookGraphql.slnx -m:1 --tl:off
dotnet build EduSubmit/GraphqlSubmissionSystem/GraphqlSubmissionSystem.slnx -m:1 --tl:off
python scripts/verify.py
```

Python 3 chỉ cần cho script kiểm chứng tùy chọn, dùng thư viện chuẩn, không cần pip. Script ghi dự đoán trước khi gửi HTTP, mở hai server riêng nếu cổng đang trống, chạy 28 ca và hai máy khách, đo byte, rồi dừng đúng hai server của nó. Không tự tắt server đang có trên máy. Dữ liệu trong bộ nhớ được tạo lại sau mỗi lần chạy.

Minh chứng: [kết quả 28 ca](evidence/results.json), [dự đoán](evidence/predictions.json), [Book client](evidence/book-client.txt), [Edu client](evidence/edu-client.txt). Các log là output thật của lần chạy, không thay thế ảnh viết tay.

## Nộp lớp

Đặt thư mục này dưới `Lưu Quang Lực - dtc245200349/Bai4/`. Một PR cho hai phần, tiêu đề `Bai4 - dtc245200349 - Lưu Quang Lực`; giữ lịch sử commit theo bước. Thư mục `.git`, bin và obj không đưa vào snapshot nộp lớp.

## Ảnh kết quả

- [Build 0 lỗi của hai solution](evidence/build.jpg)
- [BookGraphql: hai dạng dữ liệu và errors](evidence/book-queries.jpg)
- [EduSubmit: truy vấn và so sánh byte](evidence/edu-queries.jpg)
- [EduSubmit: tám ca Phá thử](evidence/edu-faults.jpg)

Đây là ảnh VS Code hiển thị bản tóm tắt từ output HTTP đã chạy; log máy khách nguyên bản và JSON đầy đủ vẫn có trong evidence. Chưa có ảnh viết tay PI 4.2.
