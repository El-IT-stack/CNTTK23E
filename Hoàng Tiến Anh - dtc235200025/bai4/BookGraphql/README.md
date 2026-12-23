# Bài 4 - Phần 1: BookGraphql

## 1. Cấu trúc và cách chạy
- **Máy chủ (`BookGraphql.Api`):** Chạy tại `http://localhost:5200`, cung cấp `GET /` và một điểm cuối duy nhất `POST /graphql`.
- **Máy khách (`BookGraphql.Client`):** Gửi 3 truy vấn (`compactQuery`, `fullQuery`, `invalidQuery`) bằng `HttpClient` và đọc dữ liệu bằng `JsonElement`.

### Lệnh chạy
Terminal 1 (máy chủ):
```powershell
dotnet run --project src/BookGraphql.Api --urls http://localhost:5200