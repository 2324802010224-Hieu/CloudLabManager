# GitOps và phê duyệt

```mermaid
sequenceDiagram
  participant L as Giảng viên
  participant API as API
  participant Git as GitHub
  participant A as Argo CD
  participant K as Kubernetes
  L->>API: Yêu cầu cấp phát
  API->>API: Tạo LabId và ghi hàng đợi
  API->>Git: Commit theo lô và mở PR
  Git->>Git: Kiểm tra schema, manifest, chính sách
  L->>Git: Người có quyền duyệt và merge
  A->>Git: Đọc nhánh bảo vệ
  A->>K: Namespace → hạn mức và policy → RBAC → mẫu
  API->>K: Kiểm tra Namespace, RBAC và Pod Ready
  API->>API: Lưu bằng chứng sẵn sàng
```

```mermaid
flowchart LR
  PR[Pull Request] --> Validation[Kiểm tra YAML và policy]
  PR --> CI[Build và test]
  Validation --> Review[Yêu cầu duyệt]
  CI --> Review
  Review --> Main[Nhánh đã bảo vệ]
  Main --> Sync[Argo CD đồng bộ]
  Main --> Plan[Terraform plan theo SHA]
  Plan --> approval[GitHub Environment phê duyệt]
  approval --> Apply[Terraform apply]
```

Các tệp `gitops/environments/<classId>/<labId>.yaml` dùng cú pháp JSON hợp lệ trong YAML 1.2 để renderer hoạt động với Python chuẩn. Khai báo được giữ qua Retired. Manifest của Purging vắng mặt trong thư mục lớp nhưng ConfigMap neo vẫn tồn tại. Renderer xác thực trường bất biến, số lượng tối đa 50 thay đổi và thứ tự vòng đời. ApplicationSet tạo một Application cho mỗi lớp, bật self-heal và prune. Namespace được kiểm soát bằng `Prune=confirm`. [Argo CD Sync Options](https://argo-cd.readthedocs.io/en/stable/user-guide/sync-options/)

## Bảo vệ kho

- Yêu cầu PR, duyệt độc lập, reset duyệt khi commit thay đổi, kiểm tra GitOps validation và cập nhật với nhánh đích trước khi merge. Bật merge queue hoặc chạy lại check trên commit hiện tại ngay trước khi merge để kiểm tra thời hạn. Bảo vệ trước force-push, xóa nhánh và quyền bypass. Dùng CODEOWNERS cho renderer, workflow và mẫu.
- Tắt token ghi trong workflow PR. Chạy AWS apply chỉ từ workflow thủ công trên `main`, dùng Environment yêu cầu duyệt. Giới hạn runner `cloudlab-observer` vào repo và environment tin cậy.
- Mặc định adapter GitHub dùng fine-grained token thuộc một tài khoản tự động riêng, giới hạn một kho, quyền Contents read/write, Pull Requests read/write và Actions read. Cấp thời hạn ngắn và luân chuyển qua secret. GitHub App có thể cấp installation token cho cùng adapter nếu lớp triển khai chủ động cấp mới trước khi hết hạn. `GITHUB_TOKEN` mặc định của workflow không phù hợp để tạo PR cần chạy workflow khác.
- Lịch bù dùng `CLOUDLAB_API_URL` và `CLOUDLAB_SCHEDULER_KEY`. Lịch GitHub có thể tới trễ. Worker quét độc lập mỗi chu kỳ và người vận hành có thể chạy workflow thủ công. Mặc định giữ bước duyệt PR ở mọi chuyển trạng thái.
- Nếu hai lô cùng lớp xung đột, rà diff đối với commit mới nhất. Thử lại hoặc cập nhật nhánh PR theo chính sách bảo vệ và kiểm tra lại bản sinh. Đừng gửi lại thao tác với một LabId khác để sửa lỗi cũ.
