# Xử lý lỗi

| Dấu hiệu | Cách kiểm tra |
|---|---|
| Docker CLI có nhưng Engine không chạy | Mở Docker Desktop, bật WSL2 engine, chạy `docker version` |
| API trả 503 hoặc nginx 502 | Xem `docker compose ps` và `docker compose logs api`. Kiểm tra PostgreSQL healthy và mật khẩu hiện hành |
| Không load OpenAPI | Dùng `/openapi/v1.json` trong Demo hoặc môi trường Development |
| PR không chạy kiểm tra | Xác minh token tài khoản tự động, bảo vệ nhánh, kho có workflow GitOps validation và Actions được bật |
| Namespace chờ prune | Xác nhận danh sách đối tượng và kích hoạt phê duyệt xóa của Argo CD trên Application lớp |
| Namespace Terminating hoặc PV Retain | Kiểm tra sự kiện, PVC, PV, finalizer, controller và đĩa AWS. Lưu biên bản, xử lý đối tượng có quyền sở hữu rồi dùng Thử lại |
| State bị khóa | Kiểm tra tác vụ đang chạy, stdout backend S3, quyền lockfile và pipeline concurrency. Dùng timeout để chờ khóa |
| CPU/RAM báo dữ liệu cũ | Kiểm tra Prometheus query, endpoint, quyền scrape và chu kỳ worker |
| Không có dữ liệu AWS CUR | Đợi kỳ xuất dữ liệu hoặc rà quyền. Báo cáo chi phí ước tính và phần chưa đối chiếu |
