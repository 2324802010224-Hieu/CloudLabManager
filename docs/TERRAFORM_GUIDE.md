# Vận hành Terraform

`infrastructure/terraform/environments/aws` là thư mục hạ tầng nền. Module tạo VPC, subnet theo AZ, NAT, IAM, Security Group, EKS, node và CSI. Biến, outputs và provider lock có trong kho. Cấu hình mặc định dùng một NAT để kiểm soát chi phí và cùng cấu hình cho hai phương án đối chứng.

```powershell
Set-Location .\infrastructure\terraform\environments\aws
terraform fmt -check -recursive ../..
terraform init -backend=false
terraform validate
```

Khi đã có tài khoản được phép, sao chép hai tệp ví dụ thành tệp riêng, điền region, AZ, API CIDR và bucket. Khoá S3 dùng `use_lockfile`, mã hóa và versioning. [S3 backend](https://developer.hashicorp.com/terraform/language/backend/s3)

```powershell
terraform init -backend-config=backend.hcl -lockfile=readonly
terraform plan -lock-timeout=2m -out=approved.plan
terraform show approved.plan
```

Workflow áp dụng đúng plan được duyệt và cùng SHA. Nếu State đổi, lập lại plan rồi xin duyệt. Khi kết thúc đợt, chạy `terraform plan -destroy -out=cleanup.plan` từ cấu hình đã duyệt và kiểm tra toàn bộ phụ thuộc. Chỉ áp dụng `cleanup.plan` theo phê duyệt vận hành cho đợt đó. Với tài nguyên riêng được bổ sung trong thí nghiệm, dùng khóa State độc lập và kiểm tra xóa phụ thuộc trước.
