# Báo cáo Thực hành Bài 4: Các kiểu API phía máy khách – REST và GraphQL

- **Sinh viên thực hiện:** Trịnh Ngọc Tường
- **Mã sinh viên:** `dtc245200211`
- **Lớp:** K23.K1.D2.2627.CNTT K23E
- **Học phần:** Phát triển ứng dụng phân tán
- **Giảng viên hướng dẫn:** TS. Dương Thu Mây

---

## 1. Cấu trúc thư mục nộp bài `Bai4`

```text
Bai4/
├── README.md                              # Báo cáo tổng hợp Bài 4 (Phần 2 & Phần 3)
├── anh/                                   # Thư mục ảnh minh chứng chạy thật & bài viết tay
│   ├── ket-qua-chay1.png                  # BookGraphql: truy vấn rút gọn
│   ├── ket-qua-chay2.png                  # BookGraphql: truy vấn đầy đủ (phần đầu)
│   ├── ket-qua-chay3.png                  # BookGraphql: truy vấn đầy đủ (phần sau)
│   ├── ket-qua-chay4.png                  # BookGraphql: truy vấn lỗi 400 (price)
│   ├── viettay.jpg                        # Luyện tập PI 4.2: viết tay 3 truy vấn A, B, C
│   ├── EduSubmit1.png                     # EduSubmit GraphQL: truy vấn gọn sinh viên
│   ├── EduSubmit2.png                     # EduSubmit GraphQL: bảng điều khiển giảng viên + maxPoints
│   └── EduSubmit3.png                     # EduSubmit GraphQL: lỗi 400 + so sánh 624 byte vs 189 byte
├── BookGraphql/                           # Phần 2: Thực hành GraphQL cơ bản (cổng 5200)
│   ├── BookGraphql.slnx
│   ├── .gitignore
│   ├── README.md                          # Chi tiết kết quả chạy, Phá thử (6 dòng), PI 4.2
│   ├── requests.http                      # 9 ca kiểm thử
│   └── src/
│       ├── BookGraphql.Api/
│       └── BookGraphql.Client/
└── GraphqlSubmissionSystem/               # Phần 3: Áp dụng GraphQL vào EduSubmit (cổng 5000)
    ├── GraphqlSubmissionSystem.slnx
    ├── .gitignore
    ├── README.md                          # Thiết kế, Giải thích kỹ thuật, Phá thử (8 ca), BT4 SDL
    ├── requests.http                      # 14 ca kiểm thử (REST + GraphQL + BT1 maxPoints + 8 ca Phá thử)
    └── src/
        ├── Submission.GraphqlApi/         # Program.cs + SimpleGraphqlExecutor.cs
        └── Submission.GraphqlClient/      # 3 truy vấn + đo byte REST vs GraphQL
```

---

## 2. Thiết kế EduSubmit GraphQL (5 câu hỏi thiết kế – Slide 52)

1. **① Trường nào?** Danh sách bài tập phía sinh viên: `id`, `title`, `isOpen`. Bảng điều khiển giảng viên: `id`, `title`, `dueDate`, `maxPoints`, `submissionCount`.
2. **② Kiểu và quan hệ?** `Assignment { id, title, description, dueDate, isOpen, maxPoints, submissionCount }`; một `Assignment` có nhiều `Submission` (`List<Submission>`).
3. **③ Điểm vào?** `Query.assignments` qua một điểm cuối duy nhất `POST /graphql`.
4. **④ Resolver?** 5 trường đọc trực tiếp từ thuộc tính (`id`, `title`, `description`, `isOpen`, `maxPoints`); `dueDate` định dạng chuỗi `"yyyy-MM-dd"`; `submissionCount` là trường tính ra từ `Submissions.Count`.
5. **⑤ Lỗi?** Truy vấn rỗng, sai dạng `assignments { ... }`, hoặc có trường ngoài lược đồ hỗ trợ -> `400 Bad Request` kèm `{ "data": null, "errors": [...] }`. Truy vấn hợp lệ -> `200 OK` kèm `{ "data": { "assignments": [...] }, "errors": null }`.

---

## 3. Giải thích kỹ thuật (Tiêu chí 3)

- **Vì sao máy chủ dùng `Dictionary<string, object?>` (`ShapeBook`, `ShapeAssignment`)?**
  Khi máy khách chỉ hỏi một tập con trường, nếu trả về trực tiếp `record Book` hay `record Assignment` thì bộ tuần tự hóa JSON sẽ xuất toàn bộ thuộc tính, gây dư thừa (*over-fetching*). Dùng `Dictionary<string, object?>` cho phép **chỉ đưa vào từ điển đúng các khóa nằm trong `requestedFields`**, giúp JSON trả về khớp chính xác hình dạng truy vấn.
- **Vì sao máy khách dùng `JsonElement?` (`GraphqlResponse`)?**
  Cùng một điểm cuối `POST /graphql` nhưng mỗi truy vấn trả về một hình dạng JSON khác nhau nên không thể dùng một DTO cố định. `JsonElement?` cho phép đọc linh hoạt `Data` sau khi máy khách đã kiểm tra `!response.IsSuccessStatusCode` và `body?.Errors`.
- **Chọn REST hay GraphQL cho EduSubmit?**
  Kết hợp cả hai: giữ **REST** cho các thao tác cốt lõi (tạo bài tập, nộp bài, đọc trạng thái một lượt nộp) để tận dụng hợp đồng rõ, mã trạng thái HTTP chuẩn và cache HTTP; dùng **GraphQL** cho danh sách bài tập theo từng màn hình (`id, title, isOpen` cho sinh viên và `id, title, dueDate, maxPoints, submissionCount` cho giảng viên) nhằm giảm dư thừa dữ liệu từ **624 byte** xuống **189 byte** (**nhẹ hơn 69.7%**).

---

## 4. Minh chứng Phần 2: `BookGraphql` (cổng 5200)

- Báo cáo chi tiết, **Bảng Phá thử (6 dòng)** và phần gõ tay **PI 4.2**: [BookGraphql/README.md](BookGraphql/README.md)
- Kịch bản 9 ca kiểm thử: [BookGraphql/requests.http](BookGraphql/requests.http)

### 4.1. Kết quả chạy thật 2 tiến trình (`BookGraphql.Api` & `BookGraphql.Client`)

![BookGraphql kết quả chạy 1](anh/ket-qua-chay1.png)
![BookGraphql kết quả chạy 2](anh/ket-qua-chay2.png)
![BookGraphql kết quả chạy 3](anh/ket-qua-chay3.png)
![BookGraphql kết quả chạy 4](anh/ket-qua-chay4.png)

### 4.2. Bài viết tay Luyện tập PI 4.2 (BookGraphql mở rộng)

![Bài viết tay PI 4.2](anh/viettay.jpg)

---

## 5. Minh chứng Phần 3: `GraphqlSubmissionSystem` – EduSubmit GraphQL (cổng 5000)

- Báo cáo chi tiết, **Bảng Phá thử (8 ca)** và **BT4 SDL**: [GraphqlSubmissionSystem/README.md](GraphqlSubmissionSystem/README.md)
- Kịch bản 14 ca kiểm thử (gồm BT1 `maxPoints` và 8 ca Phá thử): [GraphqlSubmissionSystem/requests.http](GraphqlSubmissionSystem/requests.http)

### 5.1. Kết quả chạy thật 2 tiến trình & Đo kích thước byte (`624 byte` vs `189 byte`)

![EduSubmit GraphQL kết quả chạy 1](anh/EduSubmit1.png)
![EduSubmit GraphQL kết quả chạy 2](anh/EduSubmit2.png)
![EduSubmit GraphQL kết quả chạy 3](anh/EduSubmit3.png)

---

## 6. Hướng dẫn chạy kiểm tra nhanh

```powershell
# 1. Chạy Phần 2: BookGraphql (cổng 5200)
cd "Bai4/BookGraphql"
dotnet run --project src/BookGraphql.Api --urls http://localhost:5200
# Terminal khác:
dotnet run --project src/BookGraphql.Client -- http://localhost:5200

# 2. Chạy Phần 3: EduSubmit GraphQL (cổng 5000)
cd "Bai4/GraphqlSubmissionSystem"
dotnet run --project src/Submission.GraphqlApi --urls http://localhost:5000
# Terminal khác:
dotnet run --project src/Submission.GraphqlClient -- http://localhost:5000
```
