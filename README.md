# CloudLab Manager

CloudLab Manager là nguyên mẫu của Nhóm 18, Viện Công nghệ số, Trường Đại học Thủ Dầu Một. Giảng viên có thể cấp phát môi trường thực hành Kubernetes theo danh sách lớp, duyệt gia hạn, theo dõi tài nguyên và thu hồi môi trường khi hết hạn. Dự án dùng Terraform cho hạ tầng AWS và GitOps cho vòng đời môi trường.

## Yêu cầu

- Demo trên Windows 11 cần PowerShell và Docker Desktop đang chạy Linux containers với Docker Compose v2. Demo chạy cục bộ và dùng dữ liệu giả lập.
- Chạy kiểm thử trực tiếp cần .NET SDK 10, Node.js 22.12 trở lên trong nhánh 22 và Python 3.13.
- Luồng GitOps trên Kind cần kho GitHub được cấp quyền và các công cụ trong [hướng dẫn Local](docs/LOCAL_SETUP.md). Triển khai EKS cần tài khoản AWS được cấp quyền theo [hướng dẫn AWS](docs/AWS_DEPLOYMENT.md).

## Cài đặt và chạy Demo

Sau khi clone kho, mở PowerShell tại thư mục gốc của dự án.

```powershell
.\scripts\setup\demo-env.ps1
docker compose up --build -d
docker compose ps
```

Mở [trang đăng nhập](http://localhost:5173/login). Mật khẩu Demo nằm ở dòng `DEMO_PASSWORD` trong tệp `.env` vừa tạo. API trực tiếp ở [cổng 5080](http://localhost:5080/swagger), UI và API proxy ở cổng 5173.

| Vai trò | Email Demo |
|---|---|
| Giảng viên | lecturer@cloudlab.test |
| Giảng viên lớp khác | lecturer2@cloudlab.test |
| Sinh viên | student01@cloudlab.test |
| Quản trị viên | admin@cloudlab.test |

50 tài khoản giả lập có email `student01@cloudlab.test` đến `student50@cloudlab.test`. Demo mô phỏng Kubernetes và chi phí, đồng thời lưu nghiệp vụ trong PostgreSQL thật. Dừng các container bằng `docker compose stop`. Dữ liệu được lưu trong volume.

## Biến môi trường

Script cài đặt tạo `.env` với giá trị ngẫu nhiên ở lần chạy đầu. Nếu muốn cấu hình thủ công, chạy `Copy-Item .env.example .env` và điền các giá trị trước khi khởi động Docker Compose.

| Biến | Mục đích |
|---|---|
| `POSTGRES_PASSWORD` | Mật khẩu PostgreSQL của Demo |
| `JWT_KEY` | Khóa ký phiên đăng nhập, dùng giá trị ngẫu nhiên dài ít nhất 32 ký tự |
| `DEMO_PASSWORD` | Mật khẩu chung của tài khoản Demo, dài ít nhất 12 ký tự |

Giữ `.env` trên máy chạy Demo. Đặt bí mật của workflow trong GitHub Secrets.

## Chạy kiểm thử

Tại thư mục gốc, chạy các lệnh kiểm thử giống CI cho API và GitOps. Cài thêm thư viện phân tích để chạy bộ kiểm thử nghiên cứu.

```powershell
dotnet test backend/CloudLabManager.sln -c Release
python -m unittest discover -s scripts/testing -v -p test_gitops.py
python -m pip install -r research/requirements.txt
python -m unittest discover -s research/analysis -v
```

Trong thư mục `frontend`, kiểm tra TypeScript và bản dựng.

```powershell
npm ci
npm run lint
npm run build
```

GitHub Actions chạy các workflow [Application CI](.github/workflows/ci.yml), [GitOps validation](.github/workflows/gitops-validation.yml) và [Terraform validation](.github/workflows/terraform-validate.yml). Các lệnh kiểm thử Playwright, Docker Compose và Kind có trong [hướng dẫn kiểm thử](docs/TESTING.md).

## Cấu trúc thư mục

| Thư mục | Nội dung |
|---|---|
| `backend/` | API .NET, nghiệp vụ, dữ liệu và kiểm thử xUnit |
| `frontend/` | Giao diện React và kiểm thử Playwright |
| `gitops/`, `kubernetes/` | Trình sinh manifest và chính sách Kubernetes |
| `infrastructure/terraform/` | Các mô-đun hạ tầng AWS |
| `research/` | Thu thập, phân tích và kiểm thử số liệu |
| `scripts/`, `docs/` | Script cài đặt và kiểm chứng, tài liệu sử dụng |

## Thành viên và phần việc theo đề cương

| Thành viên | Vai trò | Phần việc phụ trách |
|---|---|---|
| Nguyễn Phương Đông | Nhóm trưởng | Kiến trúc, mô hình vòng đời, thu hồi, kiểm kê, đối soát và kiểm thử lỗi |
| Võ Đức Hiếu | Thành viên | Terraform, CI, GitOps cấp phát, tích hợp OpenCost và cấu hình đo |

Hai thành viên cùng xây dựng giao thức đo, thực hiện đối chứng, phân tích kết quả và hoàn thiện báo cáo.

## Lịch sử bản nộp

Tag `ban-nop-1` ghi lại nội dung tệp ZIP bản đầu. Tệp ZIP chứa 123 tệp nguồn và thiếu dữ liệu lịch sử Git, nên mốc này được nhập khi tạo kho. Các thay đổi sau mốc này được ghi bằng commit mới. Xem [khai báo sử dụng AI](AI_USE.md).

## Triển khai và nghiệm thu

- [Tiến độ và mức kiểm chứng](PROGRESS.md)
- [Kiến trúc và ranh giới sở hữu](docs/ARCHITECTURE.md)
- [Kind và cấu hình Local](docs/LOCAL_SETUP.md)
- [GitHub, Argo CD và phê duyệt](docs/GITOPS_GUIDE.md)
- [Terraform và AWS EKS](docs/AWS_DEPLOYMENT.md)
- [Hướng dẫn thực nghiệm RQ1–RQ5](docs/RESEARCH_EXPERIMENT.md)
- [Kịch bản trình diễn](docs/DEMO_SCRIPT.md)
