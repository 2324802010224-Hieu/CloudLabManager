# Kho trạng thái GitOps

`render.py render` đọc một khai báo từ stdin. `render.py inspect` kiểm tra tập khai báo hiện tại. `render.py inspect --base <sha>` so sánh nhánh đã duyệt và kiểm tra lịch sử không hồi sinh LabId. Lưu một YAML cho mỗi LabId dưới `environments/<classId>/`. Cất manifest được sinh dưới `classes/<classId>/`. Các thư mục được tạo khi yêu cầu đầu tiên merge.

```powershell
Get-Content .\declaration.yaml -Raw | python .\gitops\render.py render
python .\gitops\render.py inspect
```

PR thêm lớp sẽ có ConfigMap neo của lớp và các manifest riêng. Sau thu hồi, khai báo Retired và ConfigMap neo tiếp tục được giữ trong Git.
