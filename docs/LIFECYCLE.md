# Vòng đời và thu hồi

```mermaid
stateDiagram-v2
  [*] --> Active
  Active --> Retiring: Hết hạn hoặc thu hồi đã duyệt
  Retiring --> Purging: Đã thu quyền và xử lý lưu giữ
  Purging --> Retired: Đã kiểm kê vắng mặt
  Retired --> [*]
```

```mermaid
sequenceDiagram
  participant W as Worker
  participant G as Git và phê duyệt
  participant A as Argo CD
  participant K as API Kubernetes
  W->>G: Active → Retiring
  A->>K: Bỏ RoleBinding và dừng mẫu
  W->>K: Xác minh từ chối quyền và kiểm kê
  W->>G: Retiring → Purging
  A->>K: Prune sau xác nhận xóa Namespace
  W->>K: Kiểm tra Namespace và PV
  W->>G: Purging → Retired sau bằng chứng
```

Active là trạng thái khai báo. Pending, Provisioning, Ready, Failed và Expired là trạng thái vận hành. PostgreSQL khóa giao dịch theo lớp, bao phủ mọi LabId trong lớp và cả tác vụ gia hạn. GitHub bảo vệ nhánh và CI kiểm tra diff trên phiên bản đích. Retry dùng lại nhánh tác vụ hoặc SHA đã merge.

Tác vụ thu quyền xác minh identity bằng SubjectAccessReview, kiểm tra RoleBinding vắng mặt và mẫu đã dừng. Để kiểm chứng phiên người dùng đầu cuối, dùng danh tính thí nghiệm và thử GET ở ca RQ4. Mẫu giới hạn quyền exec/attach. Các kết nối đã mở trong ứng dụng của sinh viên được đóng khi workload biến mất tại prune. Ghi độ trễ này riêng nếu đo phiên.

Trước Purging, xác nhận danh sách LabId trong PR và đối tượng cần xóa trên Argo CD. Nếu cần giữ dữ liệu, lưu bản sao ngoài Namespace, xác minh phục hồi và ghi tham chiếu bản sao. Sau prune, giữ bản ghi PV Retain hoặc finalizer lỗi trong hồ sơ vận hành. Điều tra controller chính chủ trước khi yêu cầu thao tác lại. Với AWS, đối chiếu dấu vết PV/disk và tag cùng Terraform State liên quan, sau đó ghi tham chiếu trước khi hệ thống yêu cầu Retired.
