# Từ điển dữ liệu thực nghiệm

Mỗi dòng môi trường ghi một LabId và RunId. Giá trị thiếu để trống. UTC đính kèm ký hiệu Z hoặc offset. `OperatorMinutes` là tổng công sức của lô, lặp lại cùng giá trị trên các dòng của lô. `CPUUsage` dùng mCPU, `MemoryUsage` dùng MiB. `ProvisionDuration` và `RetirementDuration` dùng giây. Kho dữ liệu thô riêng chỉ chứa mã giả danh.

| Tập dữ liệu | Các cột bổ sung |
|---|---|
| Vòng đời | ObjectsDue, ObjectsRemoved, ResidualObjects, RecreatedObjects |
| RQ4 | Source, RunId, Category, Expected (Allowed/Denied), Observed (Allowed/Denied/Error) |
| RQ5 | Source, Cluster, Namespace, LabId, ResourceId, FromUTC, ToUTC, CostType, EstimatedUSD, ProviderUSD |

RQ5 dùng khóa ghép cụm, Namespace, mã tài nguyên, loại chi phí và cửa sổ UTC. Ghi mỗi khoản đúng một lần. Cho phép CostType như CPU, RAM, Storage, Shared, Idle và Unallocated. Thiếu chứng từ giữ ô ProviderUSD trống.
