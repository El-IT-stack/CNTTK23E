# Ảnh minh chứng Bài 4

**Đã hoàn thành việc lưu ảnh:** 3 ảnh terminal BookGraphql và ảnh viết tay PI 4.2 đã có trong workspace, được chèn vào [README BookGraphql](BookGraphql/README.md). Không cần chụp lại các ảnh này. Phần hướng dẫn chạy bên dưới dùng khi muốn bổ sung minh chứng.

## 1. Ảnh kết quả BookGraphql

Đã nhận và xem **3 ảnh trong cuộc trò chuyện**: ảnh 1 danh sách id/title và HTTP 200 (240 byte), ảnh 2 dữ liệu đủ 5 trường HTTP 200 (533 byte), ảnh 3 lỗi price HTTP 400 (105 byte), client trở về dấu nhắc bình thường. Đây là ảnh đúng bài, không cần chụp lại.

Các tệp gốc đã được sinh viên lưu vào workspace:

```text
D:\ptudpt\bai4\BookGraphql\anh\Screenshot 2026-12-02 101449.png
D:\ptudpt\bai4\BookGraphql\anh\Screenshot 2026-12-02 101501.png
D:\ptudpt\bai4\BookGraphql\anh\Screenshot 2026-12-02 101513.png
```

Giữ nguyên tên và nội dung ảnh gốc; đường dẫn có khoảng trắng đã được mã hóa trong Markdown để hiển thị trên GitHub.

Nếu cần chạy lại, mở hai terminal VS Code:

```powershell
# Terminal 1
cd D:\ptudpt\bai4
dotnet run --project BookGraphql/src/BookGraphql.Api --no-launch-profile --urls http://localhost:5200
# Terminal 2, giữ terminal 1 đang chạy
cd D:\ptudpt\bai4
dotnet run --project BookGraphql/src/BookGraphql.Client -- http://localhost:5200
```

Chụp rõ lệnh, khối gọn, khối đủ trường và lỗi price. Các ảnh đã gửi đáp ứng nội dung này.

## 2. PI 4.2: tự viết tay A, B, C

**Đã lưu:** `D:\ptudpt\bai4\exercises\anh\viettay.jpg`, có họ tên/MSSV và đủ A/B/C. Ảnh gốc được chèn trong README. Theo sinh viên, nét gây nhầm ở JSON câu B là nét gạch sửa, không phải ký tự `$` trong khóa biến. Bản truy vấn văn bản dùng `{"variables":{"id":"3"}}` và `"Web"` như hợp đồng trang 47.

Quy định mới yêu cầu **viết tay**, nên file code hoặc ảnh chụp màn hình đáp án không thay thế được. Viết họ tên **Đàm Văn Việt**, MSSV **dtc245200682**, tiêu đề “Bài 4 – PI 4.2”, rồi viết:

```graphql
# A: kệ sách Web, chỉ lấy tên
query {
  books(genre: "Web") { title }
}

# B: chi tiết theo ID do người dùng nhập
query ChiTiet($id: ID!) {
  book(id: $id) { title author year }
}
```

Dưới câu B ghi riêng phần JSON gửi biến: `{"variables":{"id":"3"}}`. Nếu trình bày đầy đủ request, thêm query và operationName="ChiTiet"; giá trị biến không nối vào chuỗi query.

```graphql
# C: thêm sách và chỉ nhận id, title
mutation {
  addBook(
    title: "Clean Architecture",
    author: "Robert C. Martin"
  ) { id title }
}
```

Chú ý dấu `$`, dấu `!`, ngoặc kép ở chuỗi, đủ ngoặc `{}` và `()`. Đây là bài thiết kế theo schema mở rộng trang 47; **không cần chạy** ba truy vấn này với API BookGraphql cơ bản.

Ảnh `viettay.jpg` đã đủ toàn trang. Không thay ảnh giấy thật bằng ảnh tự tạo.

## 3. EduSubmit: có thể bổ sung ảnh chạy để minh chứng

Phần này đã có log máy chủ, máy khách và bảng phá thử 8 ca. Ảnh bổ sung có thể chụp bằng hai terminal:

```powershell
# Terminal máy chủ
cd D:\ptudpt\bai4
dotnet run --project EduSubmit/src/Submission.GraphqlApi --no-launch-profile --urls http://localhost:5000
# Terminal máy khách khác
cd D:\ptudpt\bai4
dotnet run --project EduSubmit/src/Submission.GraphqlClient -- http://localhost:5000
```

Nội dung nên thấy: danh sách SV, dashboard GV có count 2/1/0, lỗi score 400, dòng so sánh REST 639 và GraphQL 189 byte. Kéo terminal đến từng đoạn và chụp, không cần sửa code. Lưu vào `EduSubmit/anh/` nếu có.

## 4. Khi xong

Việc lưu, chèn ảnh và nộp GitHub đã xong. Cả hai phần nằm trong [PR #193](https://github.com/PTUDPTK23/CNTTK23E/pull/193), mở lúc 11:09 ngày 02/12/2026, trước hai hạn 12h và 21h. Xem [GIT-STATUS](GIT-STATUS.md); mọi cập nhật tiếp theo dùng cùng nhánh và PR này.
