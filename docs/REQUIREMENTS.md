# Yêu cầu và kế hoạch triển khai

Đề cương Nhóm 18 nghiên cứu vòng đời mỗi Namespace trên một cụm EKS dùng chung trong một vùng. Đơn vị quan sát là môi trường qua một lần chạy và lô theo lớp. Dùng danh tính giả lập, một học phần mô phỏng và cùng tải nền khi so sánh. Đánh giá nằm trong phạm vi vận hành kỹ thuật của Kubernetes dùng chung.

| Câu hỏi | Dữ liệu và chỉ số |
|---|---|
| RQ1 | Thời gian yêu cầu → sẵn sàng, chờ duyệt, sau duyệt và phút thao tác. Tổng hợp trung bình, trung vị và P95 |
| RQ2 | Thành công trong 30 phút, thông lượng, thời gian hoàn tất lô, CPU/RAM cụm và nhật ký nghẽn |
| RQ3 | Độ trễ phát hiện, thu quyền và kiểm kê cuối, tỷ lệ theo mốc, tồn dư, tỷ lệ xóa và tái tạo |
| RQ4 | Ma trận quyền dương/âm, quota, Pod Security, mạng, truy cập sau hạn |
| RQ5 | Bao phủ OpenCost và CUR, chi phí ước tính, hỗ trợ ghép và độ lệch trên khoản tương ứng |

Thực hiện 18 lượt cấp phát chính thức theo 3 quy mô × 2 phương pháp × 3 lần lặp, có cân bằng thứ tự. Đo dựng cụm riêng. Báo cáo kết quả theo cặp ở cấp lô và công bố dữ liệu từng lô. Tách các lượt chèn lỗi khỏi mẫu đối chứng chính.

## Thứ tự bàn giao

1. Đọc đề cương, thiết kế luồng, dữ liệu và quy tắc dự án.
2. Kiểm thử manifest hạn mức, RBAC và mạng trên Kind.
3. Kiểm tra schema và chuyển trạng thái Git rồi thử với một LabId trước khi chạy lô.
4. Triển khai API, migration, phân quyền và worker có retry.
5. Kết nối frontend cho ba vai trò.
6. Xác thực Terraform và workflow trước khi xin phê duyệt triển khai.
7. Kiểm tra Prometheus, Grafana, OpenCost, xuất dữ liệu.
8. Khóa giao thức đo sau pilot và chuẩn bị pipeline xử lý quan sát thật.
9. Chạy demo, kiểm thử tích hợp, công bố phần đã kiểm chứng.
