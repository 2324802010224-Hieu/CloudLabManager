# API CloudLab Manager

Trong Demo, mở `http://localhost:5080/swagger` hoặc tải `/openapi/v1.json`. Các API dùng JSON, UTC và JWT Bearer có hạn 50 phút. Chỉ các endpoint sức khỏe, chế độ, đăng nhập và đầu gọi lịch riêng dùng ngoài phiên JWT.

| Endpoint | Chức năng |
|---|---|
| POST /api/auth/login | Email, mật khẩu → token và vai trò |
| GET /api/dashboard | Tổng quan theo phạm vi tài khoản |
| GET/POST /api/classes | Danh sách hoặc tạo lớp |
| GET/PUT /api/classes/{id} | Chi tiết hoặc cập nhật lớp |
| POST /api/classes/{id}/students/import | Tệp multipart với trường `file` |
| POST /api/classes/{id}/assignments | Tạo bài và cửa sổ hoạt động |
| POST /api/classes/{id}/provision | `assignmentId`, `wholeClass`, `studentIds`, `idempotencyKey` |
| GET /api/environments/{id} | Môi trường, mẫu bài, sự kiện, số liệu |
| POST /api/environments/{id}/extensions | Sinh viên đề nghị gia hạn |
| POST /api/extensions/{id}/review | Giảng viên phê duyệt hoặc từ chối |
| POST /api/environments/{id}/extend | Giảng viên gia hạn trực tiếp |
| POST /api/environments/{id}/retire | Khởi tạo thu hồi trước hạn |
| POST /api/environments/{id}/evidence/{kind} | Ghi tham chiếu kiểm kê hoặc sao lưu |
| GET /api/resources | Mẫu CPU/RAM và thời điểm cập nhật |
| GET /api/costs/export?format=csv | Cửa sổ chi phí đã lọc, hỗ trợ xlsx |
| GET /api/gitops | PR, trạng thái, SHA và lỗi |
| POST /api/gitops/{id}/retry | Đưa tác vụ Failed về bước còn lại |
| GET /api/research/runs/{id}/export?format=csv | Xuất số đo đã nhập, hỗ trợ xlsx |
| POST /api/automation/expiration | Quét hạn bằng khóa riêng có tối thiểu 32 ký tự |

`202 Accepted` xác nhận đã ghi yêu cầu. Kiểm tra trang môi trường hoặc GitOps để biết kết quả. Giữ nguyên khóa idempotency nếu gửi lại cùng yêu cầu. Mã `409` biểu thị trùng môi trường hoặc trạng thái đã đổi. Mã `404` dùng cho đối tượng ngoài phạm vi được phép xem.
