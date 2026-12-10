# Sử dụng CloudLab Manager

## Giảng viên

1. Mở Lớp học và tạo lớp. Mở chi tiết để nhập CSV/XLSX với cột `email,name,studentRef`. Nếu tải danh sách thực nghiệm, dùng mã giả danh. Tài khoản mới cần quản trị viên kích hoạt.
2. Tạo bài thực hành, chọn mẫu và hồ sơ hạn mức. Kiểm tra giờ bắt đầu và kết thúc.
3. Vào Cấp phát hàng loạt và chọn lớp, bài, phạm vi. Trang Môi trường hiển thị trạng thái. Local/AWS hiển thị tiến trình PR và SHA tại GitOps Pipeline.
4. Tại chi tiết môi trường, gia hạn hoặc yêu cầu thu hồi. Trang Yêu cầu gia hạn hỗ trợ xử lý đề nghị từ sinh viên.
5. Xuất CSV/XLSX từ Chi phí hoặc Thống kê thực nghiệm.

## Sinh viên

Đăng nhập, xem lớp và hướng dẫn bài. Khi môi trường sẵn sàng, đọc Namespace và hướng dẫn kết nối do đơn vị cấp. Xem hạn dùng, CPU/RAM và chi phí ước tính của môi trường cá nhân. Xin gia hạn trước lúc hết hạn.

## Quản trị viên

Quản lý tài khoản, hồ sơ hạn mức và hướng dẫn mẫu. Mở Giám sát tài nguyên để xem node, Cấu hình để xem kết nối và thời hạn lưu mẫu giám sát. Worker dọn mẫu giám sát cũ theo ngày. Với ca Retain hoặc môi trường AWS đã Purging, ghi tham chiếu bằng chứng sau khi xác minh.
