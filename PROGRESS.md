# Tiến độ CloudLab Manager

Ngày bắt đầu: 07/12/2026.

| Giai đoạn | Trạng thái |
|---|---|
| 1. Phân tích và thiết kế | Đã đọc đề cương Nhóm 18, xác định phạm vi, RQ1–RQ5, mô hình dữ liệu và ranh giới sở hữu |
| 2. Kubernetes Local | Kind 0.31.0, Kubernetes 1.35, Calico 3.31.3. Đã xác minh Namespace, Pod Ready, RBAC, quota CPU/RAM, Pod Security, cách ly mạng dương/âm và vòng đời PVC/PV với Delete |
| 3. GitOps và vòng đời | Bộ sinh manifest và CI đã có. Argo CD đã chạy cả vòng đời trên kho Git nội bộ Kind. Kho GitHub và phê duyệt PR thật chờ thông tin tích hợp |
| 4. Backend | API .NET 10, migration EF Core và PostgreSQL 16 chạy bằng Docker Compose, OpenAPI trả HTTP 200 |
| 5. Frontend | Website tiếng Việt, ba vai trò, theme sáng/tối và giao diện responsive. Đã kiểm tra trình duyệt với hành trình giảng viên và sinh viên |
| 6. Terraform và AWS | Đã chạy fmt, init không backend và validate với AWS provider. Hạ tầng và workflow AWS chờ tài khoản nghiên cứu và phê duyệt |
| 7. Giám sát và chi phí | Prometheus và Grafana trả health, OpenCost Allocation API trả 200 trên Kind. Demo đã xuất XLSX. CUR và đối chiếu AWS chờ dữ liệu thật |
| 8. Research Analytics | API, biểu đồ theo lượt chạy, thu CSV/JSON và phân tích Python đã có. Kiểm tra phép tính RQ1–RQ5 bằng mẫu tổng hợp trong bộ kiểm thử |
| 9. Tích hợp và nghiệm thu | Demo và cụm Kind đã qua các bước kiểm tra bên dưới. Nghiệm thu nghiên cứu chính thức cần chạy 18 lượt đối chứng theo cấu hình đã khóa |

## Môi trường

Node 22.23.5 và Python 3.13.12 có sẵn. Đã tải .NET SDK 10.0.200, Kind, Helm và Terraform vào thư mục công cụ local của workspace. Docker Compose đã khởi chạy và qua kiểm thử tích hợp. Trong lần dựng lại cuối, Docker Engine gián đoạn sau lỗi Bus error. Sau khi Docker phục hồi, bản Demo được mở lại bằng image đã build trước đó. Trang đăng nhập trả HTTP 200 và tài khoản giảng viên đã vào được dashboard. Database Demo giữ lại một số lớp kiểm thử. Dùng `docker compose up --build -d` khi cần dựng image từ mã hiện tại. Không chạy AWS apply, destroy hoặc push lên GitHub.

## Kết quả đã chạy

- .NET: 8 ca xUnit qua, gồm đăng nhập, phân quyền, CSV/XLSX, khóa yêu cầu, export, thu hồi theo hạn và retry.
- Demo HTTP qua Docker Compose: 1, 10, 30 và 50 môi trường; gia hạn qua tài khoản sinh viên và duyệt qua giảng viên; thu hồi Demo đến Retired; chi phí nguồn mô phỏng; báo cáo XLSX/CSV. Nhật ký trên máy kiểm thử ở `.test-output/demo-api-final.log`.
- Playwright: hai hành trình trên Edge, giảng viên quản lý lớp và bài, sinh viên ở kích thước di động và giới hạn quyền. Ảnh trên máy kiểm thử ở `.test-output/dashboard.png`.
- Kind: Argo CD đồng bộ Active, Retiring, Purging và Retired. Đã thử truy cập chéo, truy cập sau thu quyền, mạng cùng/khác Namespace, quota, Pod Security, prune có duyệt và ba lượt refresh chống tái tạo. Ca bổ sung đã gắn PVC, xác minh hạn mức RAM và quan sát PV biến mất. Docker Desktop gián đoạn ở bước refresh cuối của ca bổ sung. Nhật ký trên máy kiểm thử ở `.test-output/kind-gitops-verified.log` và `.test-output/kind-storage-verified.log`.
- Python: 5 ca renderer và trạng thái Git, 3 ca phép tính RQ1–RQ5 dùng mẫu tổng hợp dành cho kiểm thử.
- Terraform: `terraform fmt`, `terraform init -backend=false` và `terraform validate` thành công.
- GitHub Actions: 6 workflow qua actionlint cục bộ.

## Chuẩn bị nộp lại ngày 10/12/2026

- Nhập 123 tệp từ ZIP vào commit gốc và gắn tag `ban-nop-1`. Tệp ZIP thiếu lịch sử Git. README ghi cách chạy và phần việc theo đề cương, còn `AI_USE.md` ghi phạm vi dùng Codex và người phụ trách kiểm tra.
- Kiểm thử cục bộ đã qua với 8 ca xUnit trên bản dựng Release từ mã đã commit, 5 ca Python cho GitOps, 3 ca phân tích nghiên cứu, TypeScript, bản dựng frontend, cấu hình Docker Compose và kiểm tra cú pháp 6 workflow. `.env`, bản dựng, bộ nhớ đệm và bằng chứng kiểm thử cục bộ được Git bỏ qua.
- Chạy lại Docker Compose và Playwright cần Docker Engine hoạt động. Sau khi đưa mã lên GitHub, nhóm kiểm tra Actions trên commit đã gộp trước khi gắn `ban-nop-2`. Hai thành viên tự ghi nhận đóng góp và rà soát qua tài khoản của mình.

## Kiểm tra lại theo nhận xét ngày 18/12/2026

Ngày 18/12/2026, chạy lại ca lưu trữ trên cụm thử nghiệm Kind `cloudlab`. PVC chuyển sang Bound, Argo CD đồng bộ Retiring, truy cập sau thu quyền bị từ chối, hai Namespace được prune sau phê duyệt và PV của chính sách Delete bị xóa. Sau khi đồng bộ Retired, bộ kiểm thử đợi Argo CD xử lý từng hard refresh. Cả ba lần đều xác nhận hai Namespace và PV cũ vắng mặt, ConfigMap neo của lớp vẫn tồn tại. Nhật ký nằm ở `.test-output/kind-storage-20261218.log`.

Cùng ngày, chạy lại luồng HTTP Demo qua Docker Compose trên PostgreSQL với lô 1, 10, 30 và 50, gia hạn, duyệt và thu hồi mô phỏng. Nhật ký nằm ở `.test-output/demo-api-20261218.log`. Bản đối chiếu nộp cùng báo cáo là `Nhom18_CloudLabManager_MinhChung_20261218.zip`.

Application CI của pull request 1 phát hiện cảnh báo NuGet NU1903 ở cả xUnit và bước dựng image API. Cập nhật Microsoft.Extensions.Identity.Core và image chạy ASP.NET lên 10.0.16 theo [bản vá của Microsoft](https://github.com/dotnet/aspnetcore/security/advisories/GHSA-fq9x-gv3c-8fxr). Bản Release qua 8 ca xUnit và image API mới đã dựng thành công cục bộ. CI tiếp tục kiểm tra cảnh báo khi restore.

## Điều kiện nghiệm thu còn lại

Kiểm chứng backend → GitHub PR → Argo CD trên kho được cấp quyền và xác thực trực tiếp qua danh tính OIDC hoặc EKS. Kiểm tra PVC Retain, mất kết nối, State lock và tải 10/30/50 trên cụm dùng cho thực nghiệm. Kiểm chứng kết nối backend đến số liệu giám sát chính thức, đối chiếu AWS CUR và chạy 18 lượt lấy số liệu. Hoàn thiện các điều kiện triển khai theo [Local](docs/LOCAL_SETUP.md) và [AWS](docs/AWS_DEPLOYMENT.md).
