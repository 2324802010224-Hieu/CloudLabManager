# CloudLab Manager

Nguyên mẫu nghiên cứu của Nhóm 18, Viện Công nghệ số, Trường Đại học Thủ Dầu Một. Đề tài khảo sát cấp phát và thu hồi môi trường thực hành Kubernetes theo từng sinh viên bằng Terraform và GitOps.

## Mở Demo trên Windows 11

Mở PowerShell tại thư mục `CloudLabManager` sau khi Docker Desktop báo Engine đang chạy.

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

## Triển khai và nghiệm thu

- [Tiến độ và mức kiểm chứng](PROGRESS.md)
- [Kiến trúc và ranh giới sở hữu](docs/ARCHITECTURE.md)
- [Kind và cấu hình Local](docs/LOCAL_SETUP.md)
- [GitHub, Argo CD và phê duyệt](docs/GITOPS_GUIDE.md)
- [Terraform và AWS EKS](docs/AWS_DEPLOYMENT.md)
- [Hướng dẫn thực nghiệm RQ1–RQ5](docs/RESEARCH_EXPERIMENT.md)
- [Kịch bản trình diễn](docs/DEMO_SCRIPT.md)
