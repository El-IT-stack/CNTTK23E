# Trạng thái Git và nộp bài

- Sinh viên: Đàm Văn Việt, dtc245200682; email Git **dtc245200682@ictu.edu.vn**.
- Đã kiểm tra tài khoản connector GitHub: **Viet0810**, ID 266242101, ngày 02/12/2026.
- Đã đọc README hiện tại của [repo lớp](https://github.com/PTUDPTK23/CNTTK23E/blob/main/README.md), không chỉ dựa vào bản lưu từ Bài 2.
- Fork đích: https://github.com/Viet0810/CNTTK23E.
- Thư mục nộp: `Đàm Văn Việt - dtc245200682/Bai4/BookGraphql/` và `Đàm Văn Việt - dtc245200682/Bai4/EduSubmit/`; có kèm Shared và báo cáo trong Bai4.
- Nhánh riêng: `bai4-dtc245200682`.
- Tiêu đề PR cần dùng: **Bai4 - dtc245200682 - Đàm Văn Việt**.
- Cùng một PR cho cả hai phần, head Viet0810:bai4-dtc245200682, base PTUDPTK23/CNTTK23E:main. Không dùng PR #109/nhánh Bài 3.
- Repo cục bộ `D:\ptudpt\bai4` ghi **≥8 commit thật** trong lúc triển khai, trước/sau từng nhóm bước; không phải một commit tổng hợp rồi tự tuyên bố có lịch sử.
- Đã xác minh cả tài khoản connector và tài khoản dùng bởi Git credential manager là **Viet0810** trước khi push; toàn bộ commit trên nhánh bài nộp có author/committer email **dtc245200682@ictu.edu.vn**.
- Đã đồng bộ main của fork lên main repo lớp và áp lịch sử bài làm vào đúng tiền tố thư mục sinh viên. Đã build/chạy lại 145 kiểm tra trên bản nộp, kết quả tại `evidence/submission-check/`.
- `.gitignore` loại bin, obj, .artifacts, PDF đề, bản trích xuất, cache và bản xuất submission.
- Đã có 3 ảnh gốc trong `BookGraphql/anh/` và ảnh viết tay `exercises/anh/viettay.jpg`; đã chèn ảnh vào README BookGraphql và đối chiếu lại các tiêu chí trong README tổng.
- **Đã push và mở [PR #193](https://github.com/PTUDPTK23/CNTTK23E/pull/193)** vào main repo lớp. PR đứng tên **Viet0810**, tiêu đề **Bai4 - dtc245200682 - Đàm Văn Việt**, head `Viet0810:bai4-dtc245200682`, base `PTUDPTK23:main`.
- GitHub ghi thời điểm tạo PR **2026-12-02T04:09:29Z**, tương ứng **11:09:29 ngày 02/12/2026 (UTC+7)**, trước cả hạn BookGraphql 12h và EduSubmit 21h. Cả hai phần đã có trên nhánh khi mở PR.
- Trạng thái kiểm tra sau khi mở: **Open**, không phải draft, chưa merge; diff chỉ thuộc `Đàm Văn Việt - dtc245200682/Bai4/`. Chưa có điểm hoặc phê duyệt của giảng viên.
- Commit đẩy đầu tiên khi mở PR: `655cb0921e819424d73e72e8c792c4a4d8409f64`; các cập nhật trạng thái được push thêm vào chính nhánh này.
- Repo cục bộ này có root là nội dung Bai4, **không push trực tiếp root này lên fork lớp**: sẽ sai cấu trúc. Phải áp nội dung dưới đúng tiền tố sinh viên trên một nhánh dựa từ main repo lớp, bảo toàn các thư mục khác.

## Kiểm tra cục bộ

```powershell
# Tại D:\ptudpt\bai4; -c chỉ áp dụng lệnh này, không thay config global
git -c safe.directory=D:/ptudpt/bai4 status --short
git -c safe.directory=D:/ptudpt/bai4 log --oneline
git -c safe.directory=D:/ptudpt/bai4 log --format="%h %an <%ae> %s"
git -c safe.directory=D:/ptudpt/bai4 ls-files
```

Lệnh `python prepare-submission.py` tạo thư mục đúng cấu trúc và ZIP trong submission từ **các file đã được Git theo dõi**. Script dừng nếu còn thay đổi chưa commit, tránh bỏ sót ảnh. ZIP là bản chuẩn bị cục bộ, không thay thế PR.

Đã thực hiện: đồng bộ main → áp các commit theo bước vào thư mục cá nhân → kiểm tra tệp và email → build/chạy 145 kiểm tra trên bản nộp → push nhánh → mở **một PR** → kiểm tra lại metadata và diff trên GitHub. Mã commit của repo nguồn tại Bai4 khác mã trên nhánh nộp vì lịch sử được áp dưới tiền tố thư mục sinh viên, trên main của repo lớp.

Kết nối GitHub của ứng dụng trả 403 khi mở PR vào repo lớp; thao tác mở PR đã hoàn tất bằng tài khoản Git Viet0810 được xác minh riêng. Không lưu thông tin xác thực trong bài. Bằng chứng tạo PR tại `evidence/submission-receipt.json`.

Nếu cần điền Sheet lớp, dùng URL mở thẳng thư mục trên nhánh nộp, mã hóa Unicode/khoảng trắng; không dùng trang commit hay PR cho ô “Link bài nộp”. Khi báo nộp qua GitHub thì dùng link PR. Mã commit kiểm tra ghi riêng vào cột Tag / commit.
