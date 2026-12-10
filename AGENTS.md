# Quy tắc CloudLab Manager

- Bám mục tiêu, phạm vi và RQ1–RQ5 trong đề cương Nhóm 18. Ghi quyết định có thể cấu hình trong ASSUMPTIONS.md.
- Terraform sở hữu AWS. Argo CD sở hữu manifest môi trường. Backend ghi dữ liệu nghiệp vụ, gửi yêu cầu thay đổi Git và quan sát cụm. Git sở hữu trạng thái mong muốn.
- Kiểm tra quyền và sở hữu phía API. Dùng UTC, mã giả danh, nguyên tắc quyền tối thiểu và cấu hình bí mật bên ngoài Git.
- Giữ bản ghi LabId đã thu hồi. Mọi thao tác thu hồi phải xác minh quyền, kiểm kê và điều kiện xóa trước khi tiến bước.
- Dữ liệu Demo, Local và AWS phải có nguồn rõ ràng. Kết quả nghiên cứu phải dựa trên dữ liệu thu thập thực tế.
- Chạy kiểm thử thích hợp và cập nhật PROGRESS.md sau từng giai đoạn. Ghi riêng kiểm thử chưa chạy.
- Chỉ thao tác trên cụm thử nghiệm của dự án. AWS apply/destroy và push lên GitHub cần người dùng cho phép rõ ràng.
