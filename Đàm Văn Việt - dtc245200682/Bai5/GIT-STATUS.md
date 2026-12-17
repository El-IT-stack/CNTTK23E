# Git và hồ sơ nộp Bài 5

- Sinh viên: Đàm Văn Việt, dtc245200682.
- Email author và committer: dtc245200682@ictu.edu.vn.
- Đã kiểm tra tài khoản connector GitHub và Git credential: **Viet0810**, ID 266242101, ngày 09/12/2026. Không lưu credential trong bài.
- Đã đọc README hiện tại của repo lớp PTUDPTK23/CNTTK23E và trang 63 của đề Bài 5.
- Nhánh nộp: `bai5-dtc245200682` trên fork `Viet0810/CNTTK23E`.
- Đường dẫn bài: `Đàm Văn Việt - dtc245200682/Bai5/`.
- Tiêu đề PR: `Bai5 - dtc245200682 - Đàm Văn Việt`, base `PTUDPTK23/CNTTK23E:main`.
- Repo làm việc `D:\ptudpt\bai5` có root là nội dung bài. Không push trực tiếp root này lên repo lớp; cần áp lịch sử dưới đúng tiền tố thư mục sinh viên.
- Đã có hơn tám commit thực tế theo từng chặng; không ghi lùi thời gian commit. `.gitignore` loại bin/obj, cache, PDF đề và thư mục chuẩn bị nộp.
- Đã push và mở **[PR #236](https://github.com/PTUDPTK23/CNTTK23E/pull/236)**: trạng thái Open, không phải draft, đứng tên Viet0810. GitHub ghi thời gian tạo `2026-12-09T02:51:36Z`, tương ứng **09:51:36 ngày 09/12/2026, UTC+7**.
- Commit khi mở PR: `dc5f7c0cdd270605158f2b48e6c9b64d876a4f9c`, gồm 13 commit theo chặng trên main của repo lớp. Các cập nhật hồ sơ sau đó dùng chính nhánh/PR này.
- Đã kiểm tra diff trên GitHub: chỉ có `Đàm Văn Việt - dtc245200682/Bai5/`. Đã so sánh blob của toàn bộ 58 file ở bản nguồn và bản nộp tại thời điểm mở PR, nội dung giống nhau; cả hai solution trên đường dẫn nộp cũng build 0 lỗi, 0 cảnh báo.
- Bằng chứng tạo PR tại [submission-receipt.json](evidence/submission-receipt.json), báo cáo đối chiếu tại [submission-audit.json](evidence/submission-audit.json). Đây là trạng thái nộp bài, chưa phải kết quả chấm hoặc phê duyệt của giảng viên.
- Connector GitHub trả 403 khi tạo PR vào repo lớp. Đã hoàn tất bằng Git credential của Viet0810 sau khi kiểm tra danh tính, không lưu credential hoặc token trong bài.

Kiểm tra bản làm việc:

```powershell
git -c safe.directory=D:/ptudpt/bai5 status --short
git -c safe.directory=D:/ptudpt/bai5 log --oneline
git -c safe.directory=D:/ptudpt/bai5 log --format="%h %an <%ae> %s"
```

Mã commit ở repo nguồn có thể khác mã trên nhánh nộp do áp lịch sử vào thư mục con trên main của repo lớp. Khi điền cột Tag / commit phải dùng mã đã kiểm tra trên **nhánh nộp**.
