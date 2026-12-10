# Mô hình dữ liệu

```mermaid
erDiagram
  USER ||--o{ CLASS : giang_vien
  USER ||--o{ CLASS_STUDENT : tham_gia
  CLASS ||--o{ CLASS_STUDENT : co
  CLASS ||--o{ ASSIGNMENT : giao
  TEMPLATE ||--o{ ASSIGNMENT : tham_chieu
  PROFILE ||--o{ ASSIGNMENT : han_muc
  ASSIGNMENT ||--o{ ENVIRONMENT : khoi_tao
  USER ||--o{ ENVIRONMENT : so_huu
  ENVIRONMENT ||--o{ EXTENSION : gia_han
  ENVIRONMENT ||--o{ EVENT : moc_vong_doi
  ENVIRONMENT ||--o{ USAGE : mau_giam_sat
  ENVIRONMENT ||--o{ COST : phan_bo
  USER ||--o{ AUDIT : thao_tac
  EXPERIMENT_RUN ||--o{ EXPERIMENT_METRIC : thu_thap
```

LabId và Namespace là duy nhất và bất biến. Hạn lưu UTC. Mỗi yêu cầu cấp phát ảnh chụp quota trước khi ghi Git. Ràng buộc duy nhất chống lặp LabId, thành viên lớp và yêu cầu cấp phát. Bản ghi nghiệp vụ lưu hash mật khẩu và mã danh tính giả lập. Dịch vụ triển khai cấp JWT signing key, token GitHub và thông tin truy cập cụm qua bộ quản lý bí mật.

Worker xử lý các thao tác Git từ hàng đợi bền vững. Một thay đổi Git được nhận diện qua khóa thao tác, nhánh, PR và SHA. Retry tiếp tục từ trạng thái hiện hữu. Luồng gia hạn giữ độc quyền cập nhật vòng đời khi đang chờ kết quả Git.
