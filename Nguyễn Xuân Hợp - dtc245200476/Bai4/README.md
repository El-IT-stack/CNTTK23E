# Bài 4: Các kiểu API phía máy khách — REST và GraphQL

Thư mục này chứa toàn bộ bài thực hành của Bài 4 (Phát triển ứng dụng phân tán, .NET 10 SDK):

1. [`BookGraphql/`](./BookGraphql/README.md) (Phần 2): Ví dụ tối giản tự cài đặt 5 bước của máy chủ GraphQL (`POST /graphql`, cổng `5200`) và máy khách console chọn trường.
2. [`GraphqlSubmissionSystem/`](./GraphqlSubmissionSystem/README.md) (Phần 3 · EduSubmit GraphQL): Hệ thống EduSubmit với điểm cuối `POST /graphql` (cổng `5000`), `SimpleGraphqlExecutor`, trường tính ra `submissionCount`, BT1 `maxPoints`, so sánh kích thước phản hồi với REST `GET /api/assignments`, benchmark BT3, tệp `requests.http` (11 ca kiểm thử) và bảng phá thử.

## Kiểm tra nhanh

Build cả hai solution:

```powershell
dotnet build BookGraphql/BookGraphql.slnx
dotnet build GraphqlSubmissionSystem/GraphqlSubmissionSystem.slnx
```
