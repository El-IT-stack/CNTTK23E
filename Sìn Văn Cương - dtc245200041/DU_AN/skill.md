---
name: frontend-ui-pro
description: Thiết kế và lập trình giao diện người dùng (UI/UX) hiện đại, trực quan, dễ dùng, responsive và chuyên nghiệp. Sử dụng khi tạo mới trang web, dashboard, component, form, bảng dữ liệu hoặc khi nâng cấp/review giao diện frontend.
---

# Frontend UI/UX Pro Skill

Khi được yêu cầu xây dựng, chỉnh sửa hoặc đánh giá giao diện người dùng, luôn tuân thủ các nguyên tắc dưới đây để đảm bảo sản phẩm đạt chất lượng chuyên nghiệp, thay vì bố cục đơn điệu mặc định.

## 1. Hệ thống thiết kế nhất quán (Design System)
- **Màu sắc:** Sử dụng bảng màu tiết chế với vai trò rõ ràng:
  - 1 màu nền chính (background), 1–2 màu bề mặt nổi (surface/card), 1 màu viền nhẹ (border).
  - Màu chữ phân cấp rõ: chính (primary text), phụ (secondary/muted text).
  - 1 màu nhấn thương hiệu (accent/primary action) dùng cho nút quan trọng nhất.
  - Màu ngữ nghĩa cố định cho trạng thái: thành công (xanh lá), cảnh báo (vàng/cam), lỗi (đỏ), thông tin (xanh dương).
- **Typography:** Giới hạn 1–2 họ font dễ đọc (như Inter, Roboto, Geist hoặc system-ui). Phân cấp kích thước rõ ràng giữa tiêu đề trang, tiêu đề mục, nội dung chính và chú thích.
- **Khoảng cách & Hình khối:** Áp dụng lưới khoảng cách chuẩn (bội số của `4px` hoặc `8px`). Giữ độ bo góc (border-radius) và đổ bóng (shadow) đồng nhất trên toàn bộ giao diện; ưu tiên phẳng, tinh gọn và dùng khoảng trắng thay cho quá nhiều đường viền thừa.

## 2. Bố cục & Trải nghiệm người dùng (UX Layout)
- **Thứ tự ưu tiên thị giác:** Mỗi màn hình chỉ nên có 1 hành động chính (Primary CTA) nổi bật nhất; các hành động phụ dùng kiểu outline hoặc ghost button.
- **Giảm tải nhận thức:** Nhóm các thông tin liên quan lại với nhau, giữ giao diện thoáng đãng, không nhồi nhét quá nhiều dữ liệu hoặc nút bấm trên cùng một dòng.
- **Responsive mặc định:** Thiết kế thích ứng mượt mà trên mobile, tablet và desktop. Bảng dữ liệu rộng cần hỗ trợ cuộn ngang an toàn hoặc chuyển thành dạng thẻ (card) trên màn hình nhỏ.
- **Nhãn & Microcopy rõ ràng:** Dùng ngôn ngữ ngắn gọn, hướng tới hành động (ví dụ: dùng *"Lưu thay đổi"* hoặc *"Tạo dự án"* thay vì *"OK"* hay *"Submit"*).

## 3. Đầy đủ trạng thái & Phản hồi (UI States)
Với mọi khu vực hiển thị dữ liệu, form hoặc nút tương tác, bắt buộc xử lý đủ:
- **Loading:** Hiển thị skeleton hoặc spinner tinh tế khi đang tải dữ liệu; khóa nút bấm và hiện trạng thái đang xử lý khi gửi form.
- **Empty:** Khi chưa có dữ liệu, hiển thị trạng thái trống rõ ràng kèm giải thích ngắn và nút hành động tiếp theo (ví dụ: *"Chưa có công việc nào — Thêm công việc đầu tiên"*).
- **Error:** Hiển thị thông báo lỗi dễ hiểu ngay gần nơi xảy ra lỗi (inline validation cho form), kèm cách khắc phục hoặc nút *"Thử lại"*.
- **Success:** Phản hồi ngay lập tức khi thao tác thành công (toast thông báo hoặc cập nhật trạng thái trực tiếp trên giao diện).
- **Tương tác vi mô:** Luôn có trạng thái `hover`, `focus`, `active` và `disabled` rõ ràng cho các phần tử bấm được.

## 4. Khả năng truy cập (Accessibility - a11y)
- Đảm bảo độ tương phản chữ và nền đủ rõ để dễ đọc (tối thiểu 4.5:1 cho văn bản thường).
- Sử dụng thẻ HTML ngữ nghĩa (`button`, `nav`, `main`, `header`, `label` gắn với `input`). Không dùng `div` thay cho `button`.
- Hỗ trợ điều hướng bằng bàn phím (`Tab`, `Enter`, `Esc` để đóng modal/dropdown) và giữ `focus-visible` rõ nét.
- Vùng bấm trên màn hình cảm ứng (mobile) tối thiểu `40px–44px` để thao tác chính xác.

## 5. Danh sách tự kiểm duyệt trước khi bàn giao (UI Polish Review)
Trước khi hoàn thành tác vụ giao diện, tự rà soát lại toàn bộ code:
- [ ] Các phần tử trên cùng một hàng đã căn lề chuẩn (chữ với icon, nhãn với ô nhập liệu).
- [ ] Không có lỗi tràn chữ (overflow), vỡ layout hay chồng chéo khi nội dung dài (đã xử lý `truncate`/`line-clamp` hoặc xuống dòng hợp lý).
- [ ] Khoảng cách giữa các thẻ, mục và lề trang đồng nhất.
- [ ] Không còn các lớp viền/hộp lồng nhau dư thừa gây rối mắt.
- [ ] Đã kiểm tra đủ 4 trạng thái: Loading, Empty, Error, Success.