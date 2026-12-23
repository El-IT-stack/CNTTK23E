# BÁO CÁO THỰC HÀNH BÀI 4: REST VÀ GRAPHQL (`BookGraphql` & `EduSubmit`)

- **Sinh viên thực hiện:** Thàng Xuân Lập
- **Mã sinh viên:** dtc245200571
- **Email:** dtc245200571@ictu.edu.vn
- **Lớp:** CNTT K23E - Phát triển ứng dụng phân tán
- **Giảng viên hướng dẫn:** TS. Dương Thu Mây

---

## Cấu trúc thư mục `Bai4/`

```text
Bai4/
├── .gitignore
├── README.md
├── BookGraphql/                  # Mốc trước 12h00 ngày 02/12/2026
│   ├── BookGraphql.slnx
│   ├── .gitignore
│   ├── requests.http
│   ├── README.md                 # Báo cáo chi tiết, bảng phá thử 8 ca & PI 4.2 (A, B, C)
│   └── src/
│       ├── BookGraphql.Api/
│       └── BookGraphql.Client/
└── EduSubmit/                    # Mốc trước 21h00 ngày 02/12/2026
    ├── EduSubmit.slnx
    ├── .gitignore
    ├── requests.http
    ├── README.md                 # Báo cáo chi tiết, so sánh byte REST vs GraphQL & 8 ca phá thử
    └── src/
        ├── EduSubmit.Api/
        │   ├── SimpleGraphqlExecutor.cs
        │   └── Program.cs
        └── EduSubmit.Client/
            └── Program.cs
```

---

## Tóm tắt kết quả đã kiểm thử

### 1. `BookGraphql` (cổng `5200`)
- Đầy đủ 8 bước: `BookGraphql.Api` (`GET /`, `POST /graphql`, `ParseBookFields`, `ExecuteQuery` 4 nấc, `ShapeBook`) và `BookGraphql.Client` (`HttpClient`).
- Chạy thực tế 3 truy vấn (`id, title` → 200; đủ 5 trường → 200; `price` → 400 `Truong khong ho tro: price.`).
- Bảng Phá thử 8 ca (dự đoán trước, chạy sau) và phần **PI 4.2 (3 truy vấn A, B, C cho BookGraphql mở rộng)** trong [BookGraphql/README.md](BookGraphql/README.md).

### 2. `EduSubmit` (cổng `5201`)
- `SimpleGraphqlExecutor.cs` và điểm cuối `/graphql` hỗ trợ truy vấn `assignments { ... }`, với trường `submissionCount` do resolver tính động từ danh sách `submissions`.
- `EduSubmit.Client` gửi 3 truy vấn (2 hợp lệ + 1 gây lỗi `secretKey` đọc mảng `errors` đúng cách) và đo kích thước payload thực tế cho màn hình danh sách:
  - REST (`GET /api/assignments`): **821 bytes**
  - GraphQL (`POST /graphql` – `id, title, submissionCount`): **299 bytes** (tiết kiệm **522 bytes / 63.58%**).
- Bảng Phá thử đủ 8 ca trong [EduSubmit/README.md](EduSubmit/README.md).
