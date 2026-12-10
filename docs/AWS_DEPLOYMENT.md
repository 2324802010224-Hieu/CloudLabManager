# Triển khai AWS EKS

Cần có quyền tài khoản nghiên cứu và phê duyệt kinh phí. Triển khai đề xuất một khu vực, một cụm, node cố định. Kích thước dùng cho nghiên cứu được chốt sau pilot. Kubernetes 1.35 trong tệp ví dụ cần xác nhận còn hỗ trợ chuẩn với vùng tại lúc lập kế hoạch. Dùng danh tính IAM riêng cho vận hành và danh tính giả lập EKS Access Entry với username đã ánh xạ.

1. Chuẩn bị bucket State được mã hóa, bật versioning, quyền giới hạn key State và lockfile. Giữ AWS credentials ngắn hạn qua OIDC được kho và Environment tin cậy.
2. Từ Terraform AWS workspace, chạy init, validate và plan theo [hướng dẫn Terraform](TERRAFORM_GUIDE.md). Kiểm tra chi phí EKS, EC2, NAT, EBS và CloudWatch.
3. Người có thẩm quyền duyệt plan trước khi chạy workflow apply. Terraform sở hữu hạ tầng dùng chung. Kiểm tra AWS CNI, EBS CSI và Pod Identity sau khi tạo.
4. Điền context EKS, áp dụng StorageClass gp3 của dự án và policy/observer. Bootstrap Argo CD và Prometheus/OpenCost theo script, dùng namespace quản trị riêng. Chế độ strict của VPC CNI cần policy cho CoreDNS và các kết nối nền của từng dịch vụ. Kiểm chứng DNS, API, Git và scrape trước khi mở lớp. [Cấu hình VPC CNI NetworkPolicy](https://docs.aws.amazon.com/eks/latest/userguide/cni-network-policy-configure.html)
5. Triển khai API/UI và một PostgreSQL riêng, cấp TLS và secret bên ngoài kho. Dùng `Lab__Mode=Aws`, khai báo URL Prometheus, OpenCost và các key GitOps giống Local.
6. Chạy pilot với dữ liệu giả lập. Ghi kiểm kê trước và sau bằng `scripts/inventory/collect.py`, đối chiếu State được duyệt. Chỉ dọn toàn bộ EKS sau quyết định riêng của nhóm vận hành.
