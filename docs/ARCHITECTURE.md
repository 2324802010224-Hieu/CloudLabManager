# Kiến trúc CloudLab Manager

React gửi yêu cầu tới API ASP.NET Core phân lớp. Domain mô tả trạng thái và điều kiện nghiệp vụ. Application điều phối hợp đồng tích hợp. Infrastructure lưu PostgreSQL và kết nối GitHub, Kubernetes, Prometheus, OpenCost. API và worker dùng cùng một mô hình nghiệp vụ.

```mermaid
flowchart LR
  User["Quản trị viên / Giảng viên / Sinh viên"] --> Web[React]
  Web --> API[ASP.NET Core]
  API --> DB[(PostgreSQL)]
  API -->|Mở PR| Git[GitHub]
  Git --> CI[GitHub Actions]
  CI -->|Hạ tầng dùng chung| TF[Terraform]
  TF --> EKS[Amazon EKS]
  Git --> Argo[Argo CD]
  Argo --> K8s["Kubernetes Namespace của sinh viên"]
  API -->|Đọc trạng thái| K8s
  K8s --> Metrics[Prometheus]
  Metrics --> Grafana
  Metrics --> Cost[OpenCost]
  API --> Metrics
  API --> Cost
```

```mermaid
flowchart LR
  Admin[Quản trị viên] --> Roles[Quản lý tài khoản và cấu hình]
  Lecturer[Giảng viên] --> Class[Quản lý lớp và bài thực hành]
  Lecturer --> Grant[Cấp phát, gia hạn, thu hồi]
  Student[Sinh viên] --> Own[Xem và xin gia hạn môi trường cá nhân]
  Admin --> Reports[Báo cáo vận hành]
  Lecturer --> Reports
```

## Quyền sở hữu

| Thành phần | Tài nguyên |
|---|---|
| Terraform | VPC, IAM, EKS, Managed Node Group, và phụ thuộc AWS đã khai báo trong State tương ứng |
| Argo CD | Namespace, hạn mức, RBAC, chính sách mạng, workload mẫu |
| Kubernetes controllers | Pod phát sinh, PV/volume theo CSI, tài nguyên phát sinh của workload |
| API | Tài khoản, lớp, yêu cầu, trạng thái quan sát, dữ liệu đo, audit |
| Git | Khai báo đã duyệt, manifest sinh từ mẫu, bản ghi LabId đã khóa |

```mermaid
flowchart TD
  Laptop[Windows 11 + Docker Desktop] --> Compose["Docker Compose: Web/API/PostgreSQL"]
  Compose -->|Demo| Sim[Mô phỏng có nhãn]
  Compose -->|Local| Kind["Kind + Argo CD + Calico"]
  AWS["EKS + Argo CD + Prometheus + OpenCost"] -->|AWS| Service["Web/API/PostgreSQL cấu hình riêng"]
  Git[Kho GitOps được bảo vệ] --> Kind
  Git --> AWS
```

.NET 10 và EF Core 10 dùng Npgsql 10. Vite yêu cầu Node đáp ứng phiên bản được công bố. Xác nhận phiên bản Kubernetes còn hỗ trợ chuẩn trong vùng trước khi khóa cấu hình nghiên cứu. [Npgsql](https://www.npgsql.org/efcore/release-notes/10.0.html) · [Vite](https://vite.dev/guide/) · [Vòng đời EKS](https://docs.aws.amazon.com/eks/latest/userguide/kubernetes-versions.html)
