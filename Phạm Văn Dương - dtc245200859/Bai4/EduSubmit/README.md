# Bài 4 – Phần 3: áp dụng GraphQL vào EduSubmit

Đây là solution riêng với `BookGraphql` của Phần 2. EduSubmit dùng một endpoint duy nhất `/graphql` cho hai màn hình:

- Danh sách gọn cho sinh viên: `id`, `title`, `isOpen`.
- Bảng điều khiển cho giảng viên: `id`, `title`, `dueDate`, `submissionCount`.

`submissionCount` không nằm sẵn trong `Assignment`; resolver tính từ `assignment.Submissions.Count`. Máy chủ kiểm tra selection set, argument và field trước khi trả `data` hoặc `errors`.

## Tạo/chạy theo bước trong tài liệu

```powershell
cd C:\Code_demo\Bai4
mkdir EduSubmit
cd EduSubmit
dotnet new sln -n EduSubmit
dotnet new web -n EduSubmit.Api -o src/EduSubmit.Api
dotnet new console -n EduSubmit.Client -o src/EduSubmit.Client
dotnet sln add src/EduSubmit.Api/EduSubmit.Api.csproj
dotnet sln add src/EduSubmit.Client/EduSubmit.Client.csproj
dotnet new gitignore
dotnet build
```

Trong workspace này các bước trên đã được hoàn tất thành source tương ứng trong thư mục hiện tại.

Chạy máy chủ ở terminal 1:

```powershell
cd C:\Code_demo\Bai4\EduSubmit
dotnet run --project .\src\EduSubmit.Api
```

Chạy máy khách ở terminal 2:

```powershell
cd C:\Code_demo\Bai4\EduSubmit
dotnet run --project .\src\EduSubmit.Client
```

API chạy tại `http://localhost:5000`; các ca thử nằm trong [requests.http](requests.http).

## Hai truy vấn chính

```graphql
query { assignments { id title isOpen } }
```

```graphql
query { assignments { id title dueDate submissionCount } }
```

Client luôn kiểm tra HTTP status và trường `errors` trước khi đọc `data`, nên truy vấn lỗi được hiển thị rõ ràng.
