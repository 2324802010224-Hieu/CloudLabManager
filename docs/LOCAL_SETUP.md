# Môi trường Local với Kind

## Tiền kiểm

Cài Docker Desktop, Kind, kubectl, Git, Python, PowerShell 7. Nếu chạy API trên host, cài SDK .NET 10 và PostgreSQL riêng. Frontend cần Node 22.12 trở lên với package-lock trong dự án. Cụm thử nghiệm tham chiếu dùng Kind 0.31.0, Kubernetes 1.35, Calico 3.31.3 và Argo CD 3.3.4.

1. Tạo kho GitOps riêng với nội dung renderer, bộ kiểm thử và workflow GitOps validation của dự án. Mời Argo CD bằng deploy key chỉ đọc hoặc cơ chế quản trị tương đương. Bảo vệ `main` theo hướng dẫn GitOps.
2. Lấy manifest Calico và Argo CD từ những bản phát hành đã chọn. Gọi script dưới đây với tệp đã tải. Script dùng context `kind-cloudlab`.
3. Chuẩn bị một PostgreSQL khác Demo. Khai báo cấu hình bên dưới rồi chạy API từ workspace.
4. Dùng TokenRequest cho ServiceAccount `cloudlab-observer` hoặc projected token file nếu API nằm trong cụm. Thiết lập CA của API Kubernetes và tín nhiệm chứng chỉ TLS của Argo CD trên máy chủ. Cấp token project role chỉ có quyền `applications,get`.
5. Với danh tính sinh viên, chuẩn bị OIDC và username claim cho Kind từ lúc tạo cụm hoặc dùng môi trường EKS với IAM. Dùng danh tính chính xác đã khai báo. Kiểm chứng token đăng nhập thật trước thực nghiệm. Bài kiểm thử Kind mặc định dùng impersonation do quản trị viên kích hoạt trong cụm thử nghiệm.

```powershell
.\scripts\setup\kind.ps1 -Repository 'https://github.com/ORG/cloudlab-gitops' -CalicoManifest '.\calico.yaml' -ArgoManifest '.\argo.yaml'
$env:Lab__Mode = 'Local'
$env:Lab__RenderPath = (Resolve-Path '.\gitops\render.py').Path
$env:Lab__GitHubRepository = 'ORG/cloudlab-gitops'
$env:Lab__GitBranch = 'main'
$env:Lab__KubeUrl = '<HTTPS địa chỉ API của context kind-cloudlab>'
$env:Lab__KubeCaFile = '<tệp CA PEM của Kubernetes>'
$env:Lab__KubeTokenFile = '<tệp token observer ngắn hạn>'
$env:Lab__ArgoUrl = '<HTTPS địa chỉ Argo CD đã tin cậy>'
$env:Lab__AccessGuide = 'Đăng nhập bằng cấu hình OIDC do quản trị viên cung cấp rồi dùng kubectl -n với Namespace trên trang.'
$env:ASPNETCORE_URLS = 'http://127.0.0.1:5080'
dotnet run --project .\backend\CloudLabManager.API
```

Cấu hình riêng `ConnectionStrings__CloudLab`, `Auth__Key`, `Lab__GitHubToken`, `Lab__ArgoToken`, `Lab__BootstrapAdminEmail` và `Lab__BootstrapAdminPassword` từ bộ quản lý bí mật. Mật khẩu bootstrap tối thiểu 14 ký tự. Gỡ cấu hình bootstrap sau khi tài khoản quản trị hoạt động.

Mở cửa sổ PowerShell khác, vào `frontend`, chạy `npm ci` và `npm run dev`. Vite chuyển tiếp `/api` đến API tại cổng 5080. Local dùng chung nghiệp vụ với AWS, các thay đổi Namespace đi qua Git và Argo CD.

Để kiểm chứng với một kho Git nội bộ trên Kind, chạy tại thư mục gốc sau khi đã cài Argo CD và policy.

```powershell
docker build -t cloudlab-kind-git:local -f scripts/testing/git-daemon.Dockerfile .
kind load docker-image --name cloudlab cloudlab-kind-git:local
python scripts/testing/kind_gitops.py --run
```
