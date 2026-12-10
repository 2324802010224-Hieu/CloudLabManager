# Kiểm thử và bằng chứng

## Trình tự kiểm thử

| Tầng | Lệnh hoặc bộ kiểm tra | Bằng chứng |
|---|---|---|
| Unit + API | `dotnet test backend/CloudLabManager.sln` | xUnit. Kiểm tra quyền, chống trùng, vòng đời và retry |
| Frontend | `npm ci`, `npm run lint`, `npm run build` trong frontend | TypeScript và Vite |
| Trình duyệt | `npm test` trong frontend với `CLOUDLAB_DEMO_PASSWORD` và stack local đang chạy | Playwright. Dùng `CLOUDLAB_BROWSER_CHANNEL=msedge` nếu dùng Edge |
| Demo API | `python scripts/testing/demo_api.py` với `CLOUDLAB_DEMO_PASSWORD` | Luồng HTTP thực qua nginx, API và PostgreSQL. Dùng database Demo kiểm thử |
| Schema | `python -m unittest discover -s scripts/testing -v` | Renderer và năm mẫu |
| Research Analytics | `python -m unittest discover -s research/analysis -v` | Kiểm tra phép tính bằng mẫu tổng hợp, sau khi cài requirements |
| Kind | `python scripts/testing/kind_gitops.py --run` | Repo Git nội bộ trong cluster, Argo CD, hai Namespace và so sánh kết quả policy |
| Terraform | `terraform fmt -check -recursive ../..`, `terraform init -backend=false`, `terraform validate` trong thư mục AWS | Xác thực IaC không cần tài khoản AWS |

## Cách ghi nhận

Ghi phiên bản và SHA, kết quả, stdout đã lọc bí mật, và phạm vi mỗi lần chạy. Test trên Kind chứng minh hành vi cụm thử nghiệm. Chạy riêng luồng PR trên kho GitHub có nhánh bảo vệ để xác minh quyền token, thời gian phê duyệt và status checks. Cấu hình chính thức phải kiểm tra trên EKS trước khi dùng cho lớp.

Danh sách ca cần có cho EKS và pilot gồm kube API/token người dùng, RBAC trong và ngoài hạn, quota CPU/RAM, NetworkPolicy, PVC Delete/Retain, ARGO gián đoạn, State lock, xung đột gia hạn, chạy lại, kiểm kê theo tag và số liệu CUR. Xem trạng thái đã chạy tại [PROGRESS.md](../PROGRESS.md).
