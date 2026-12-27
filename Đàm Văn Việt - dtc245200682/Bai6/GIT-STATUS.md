# Trạng thái nộp lại Bài 6

- Sinh viên Đàm Văn Việt — dtc245200682, tài khoản Viet0810, email Git dtc245200682@ictu.edu.vn.
- Nhánh mới: bai6-nop-lai-dtc245200682; thư mục Đàm Văn Việt - dtc245200682/Bai6/.
- PR cũ #287 đã merge và closed lúc 13:36:35 ngày 17/12/2026 giờ Việt Nam; không còn mở để đóng.
- Bộ ảnh nộp lại trong anh/: CD1, CD2, PT1, PT2, PT3a/b, PT4a/b, HTTP; tất cả PNG ≤ 1 MB, có lệnh/kết quả/đường dẫn MSSV/commit.
- Đã build và chạy lại 19 kiểm tra chính, 4 kiểm tra broker thành công. README nhúng ảnh vào bảng đối chiếu.
- Đã push nhánh nộp lại và mở [PR #339](https://github.com/PTUDPTK23/CNTTK23E/pull/339) vào main repo lớp; đã xác nhận open, không draft.
- Đã kiểm tra qua API GitHub: 9 commit mới; 85 file thay đổi chỉ thuộc Bai6; không bin/obj. Biên nhận tại evidence/resubmission-receipt.json.
- Commit mã nguồn/kiểm thử trong ảnh: 6e21638; các commit sau ghi nhận ảnh, log và báo cáo.

## Sửa PR #383 ngày 27/12/2026
- PR hiện tại: https://github.com/PTUDPTK23/CNTTK23E/pull/383 (tiếp tục nhánh cũ, không mở PR mới).
- Gộp main mới nhất, khôi phục đủ 32 tệp minh chứng cũ. Chênh lệch với main chỉ trong Bai6; không xóa tệp.
- Mã nguồn giữ nguyên so với bản đã nộp. Hai solution build thành công, 0 lỗi; có cảnh báo NU1900 do không truy cập được dịch vụ kiểm tra lỗ hổng NuGet.
- Không chạy lại RabbitMQ; giữ bằng chứng kiểm thử thực tế trước đó. Biên nhận: evidence/pr383-repair.json.
