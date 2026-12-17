# Bài 4 – Phần 2: BookGraphql

Đây là solution riêng của Phần 2 trong tài liệu. Máy chủ và máy khách dùng một endpoint `/graphql` để truy vấn dữ liệu sách theo đúng selection set của client, không dùng gói NuGet GraphQL.

## Tạo/chạy theo bước trong tài liệu

```powershell
cd C:\Code_demo\Bai4
mkdir BookGraphql
cd BookGraphql
dotnet new sln -n BookGraphql
dotnet new web -n BookGraphql.Api -o src/BookGraphql.Api
dotnet new console -n BookGraphql.Client -o src/BookGraphql.Client
dotnet sln add src/BookGraphql.Api/BookGraphql.Api.csproj
dotnet sln add src/BookGraphql.Client/BookGraphql.Client.csproj
dotnet new gitignore
dotnet build
```

Chạy máy chủ ở terminal 1:

```powershell
cd C:\Code_demo\Bai4\BookGraphql
dotnet run --project .\src\BookGraphql.Api
```

Chạy máy khách ở terminal 2:

```powershell
cd C:\Code_demo\Bai4\BookGraphql
dotnet run --project .\src\BookGraphql.Client
```

API chạy tại `http://localhost:5200`; các truy vấn nằm trong [requests.http](requests.http).

## Ba truy vấn thực hành

1. `books { id title author year genre }` – lấy danh sách sách.
2. `books(genre: "Web") { id title }` – lọc bằng argument.
3. `book(id: $id) { title author year }` – truy vấn chi tiết bằng variable.

Ca thử field `price` trong `requests.http` trả HTTP 400 và `errors` rõ ràng.
