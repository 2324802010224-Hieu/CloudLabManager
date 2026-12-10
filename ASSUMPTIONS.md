# Giả định triển khai

| Hạng mục | Quyết định | Cách chốt |
|---|---|---|
| Vùng AWS | Tài liệu gợi ý `ap-southeast-1` | Nhóm duyệt vùng và ước tính chi phí trước khi lập kế hoạch |
| Danh tính Kubernetes | Dùng tài khoản OIDC hoặc EKS được ánh xạ tới `identityRef`. Ứng dụng hướng dẫn đăng nhập ngắn hạn | Quản trị viên cấu hình issuer và ánh xạ danh tính |
| Quyền phê duyệt | Duyệt thủ công trên nhánh bảo vệ. Chính sách tự hợp nhất cần quyết định riêng của nhóm | Bảo vệ nhánh và GitHub Environment |
| Hồ sơ lưu giữ | `Delete` mặc định. `Retain` cần biên bản sao lưu và nhật ký lưu giữ trước khi xóa | Xác nhận trên từng môi trường |
| Mốc thực nghiệm | Cửa sổ cấp phát 30 phút, hạn đề xuất 45 phút, cửa sổ thu hồi 30 phút và 2 giờ | Khóa cấu hình sau pilot |
| Kho dữ liệu | Thư mục dự án có mã nguồn và cấu hình mẫu. Kho GitOps riêng sao chép bộ kiểm tra và giữ khai báo đang hoạt động | Điền cấu hình repository theo môi trường |
| Thời điểm kết thúc đề tài | Tháng 7/2027, ngày cụ thể do nhóm xác nhận | Đề cương chưa chốt ngày |
