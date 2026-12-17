# Bài thực hành 4: REST và GraphQL

Đàm Văn Việt – dtc245200682  
Email: dtc245200682@ictu.edu.vn  
Ngày thực hành: 02/12/2026

Bài làm gồm hai chương trình BookGraphql và EduSubmit. Mỗi chương trình có một máy chủ ASP.NET Core và một máy khách console dùng HttpClient.

- [BookGraphql](BookGraphql/README.md): truy vấn danh sách sách, thử chọn trường và xử lý truy vấn sai.
- [EduSubmit](EduSubmit/README.md): truy vấn bài tập cho sinh viên, giảng viên và đo kích thước phản hồi.

## Cách chạy

Máy cần cài .NET SDK 10. Mở terminal tại thư mục Bai4, build hai solution:

```powershell
dotnet build BookGraphql/BookGraphql.slnx
dotnet build EduSubmit/GraphqlSubmissionSystem.slnx
```

Với BookGraphql, chạy máy chủ ở terminal thứ nhất:

```powershell
dotnet run --project BookGraphql/src/BookGraphql.Api --no-launch-profile --urls http://localhost:5200
```

Sau đó mở terminal thứ hai để chạy máy khách:

```powershell
dotnet run --project BookGraphql/src/BookGraphql.Client -- http://localhost:5200
```

Với EduSubmit, cũng mở hai terminal và chạy lần lượt:

```powershell
# Máy chủ
dotnet run --project EduSubmit/src/Submission.GraphqlApi --no-launch-profile --urls http://localhost:5000
# Máy khách
dotnet run --project EduSubmit/src/Submission.GraphqlClient -- http://localhost:5000
```

Cần giữ thư mục Shared vì hai client cùng dùng GraphqlHttp.cs trong đó. Nếu cổng 5000 hoặc 5200 đang được sử dụng thì dừng chương trình cũ trước khi chạy.

## Kết quả

Hai solution build thành công, không có lỗi hoặc cảnh báo. BookGraphql trả danh sách sách với hai cách chọn trường và báo lỗi khi hỏi trường price. EduSubmit trả danh sách cho sinh viên, bảng bài tập cho giảng viên và báo lỗi khi hỏi trường score.

Ảnh chạy BookGraphql, bài viết tay A/B/C, bảng phá thử và kết quả đo byte nằm trong README của từng phần.

Để gửi request thủ công, mở [BookGraphql/requests.http](BookGraphql/requests.http) hoặc [EduSubmit/requests.http](EduSubmit/requests.http) bằng REST Client trong VS Code.

Có thể chạy toàn bộ kiểm thử bằng Python 3.10 trở lên:

```powershell
# Dừng hai API trước khi chạy
python verify.py
```

Kết quả đã lưu gồm 34 request và 145 điều kiện kiểm tra. Xem [log kiểm thử](evidence/verification-results.txt), [log BookGraphql](evidence/client-book.txt) và [log EduSubmit](evidence/client-edu.txt).

Bài nộp: [PR #193](https://github.com/PTUDPTK23/CNTTK23E/pull/193).
