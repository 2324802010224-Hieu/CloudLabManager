# Bảo mật và phạm vi cách ly

- Sinh viên xem lớp và môi trường cá nhân. Giảng viên chỉ thao tác trên lớp của mình. Quản trị viên xem tài khoản, thiết lập, trạng thái cụm. Kiểm tra quyền thực hiện ở API trên từng truy vấn và hành động.
- Dùng JWT ký riêng từng chế độ, mật khẩu hash, giới hạn tốc độ đăng nhập và triển khai ngoài localhost qua HTTPS. Demo chỉ lắng nghe tại loopback và dùng database riêng.
- Project Kubernetes hạn chế danh tính sinh viên, hạn mức, mặc định request/limit, Service nội bộ, Pod Security Admission restricted, giới hạn StorageClass, chặn volume tham chiếu Secret và token ServiceAccount. AWS node dùng IMDSv2, giới hạn hop từ Pod.
- NetworkPolicy giới hạn giữa Namespace với ngoại lệ DNS cụm. Chọn CNI thực thi chính sách. Kiểm thử kết nối dương và âm trước thí nghiệm.
- Namespace là biên quản trị trong cụm dùng chung. Mô hình chia sẻ kernel và control plane được triển khai cho tải học tập đã kiểm soát. Tránh đưa bí mật ứng dụng hoặc dữ liệu cá nhân vào môi trường sinh viên. Kiểm tra quyền controller và giao tiếp với thành phần nền trước mỗi đợt.
- Ghi tham chiếu kiểm kê đã khử định danh. Mật khẩu, token, kubeconfig quản trị và Terraform State lưu bên ngoài Git và database nghiệp vụ.
- Tài khoản sinh viên mới từ tệp nhập ở trạng thái chờ kích hoạt. Quản trị viên đặt mật khẩu khởi tạo và chuyển thông tin qua kênh được đơn vị phê duyệt.
