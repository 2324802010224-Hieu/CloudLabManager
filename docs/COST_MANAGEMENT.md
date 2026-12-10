# Chi phí và giám sát

OpenCost phân bổ theo Namespace, USD, cửa sổ UTC và độ phân giải truy vấn 1 phút. Thu riêng khoản nhàn rỗi với `includeIdle=true` và `shareIdle=false`. Cột nguồn phân biệt `SIMULATED`, `OPENCOST_ESTIMATE` và `AWS_CUR_2_0`. Báo cáo dùng riêng từng cửa sổ. Snapshot giai đoạn thu hồi có thể bao phủ các cửa sổ định kỳ nên cần tránh cộng hai lần. [OpenCost Allocation API](https://opencost.io/docs/integrations/api/#allocation-api)

Cài kube-prometheus-stack và OpenCost bằng `scripts/setup/monitoring.ps1`. Xem Grafana qua cổng chuyển tiếp hoặc HTTPS nội bộ. Dùng biến `Lab__PrometheusUrl`, `Lab__OpenCostUrl` cho backend. Giao diện báo thời gian mẫu mới nhất. Kubelet phải cung cấp số liệu lưu trữ để dashboard có giá trị Storage.

Xuất CUR 2.0 với resource IDs và EKS split cost ở tài khoản phù hợp. Chuẩn hóa về cùng cửa sổ, Cluster/Namespace, resource ID, loại chi phí và USD. Màn hình AWS hỗ trợ nhập mảng JSON gồm `scope,from,to,amount,matchKey`. Dùng tập dòng chuẩn hóa và `research/analysis/analyze.py` để tính bao phủ và độ lệch. Xử lý riêng thuế, tín dụng, discount và những dòng chưa ghép. [AWS split cost allocation](https://docs.aws.amazon.com/cur/latest/userguide/split-cost-allocation-data.html)

Kinh phí cả đề tài 4.990.000 VNĐ. Dùng bảng ước tính đã duyệt để chọn vùng, giờ thử nghiệm, EKS, EC2, NAT, EBS, CloudWatch và lưu trữ bằng chứng. AWS Budget là kênh cảnh báo. Khi sắp chạm ngưỡng, nhóm cần quyết định dừng lượt thử và theo dõi chi phí trễ sau thu hồi.
