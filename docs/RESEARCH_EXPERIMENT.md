# Giao thức thực nghiệm RQ1–RQ5

1. Chạy pilot trên Kind và EKS. Khóa SHA, phiên bản ảnh, cấu hình CNI, số node, hồ sơ quota, bộ bài, phiên bản công cụ và dữ liệu sinh viên giả lập. Đồng bộ UTC. Đo thời gian chuẩn bị cụm riêng.
2. Lập ma trận 18 lượt, ba cặp lặp cho mỗi quy mô 10/30/50. Luân phiên thứ tự phương pháp và giữ nguyên đầu vào trong cặp. Sau mỗi lượt, trả cụm về trạng thái nền đã ghi. Checklist thủ công thao tác từng sinh viên trên cùng mẫu và ghi công sức thực tế. Quy trình tự động ghi thời điểm tạo yêu cầu, phê duyệt, hợp nhất và Pod Ready.
3. Dùng hạn đề xuất 45 phút. Chụp mốc 30 phút cho cấp phát, sau hạn 30 phút và 2 giờ cho thu hồi. Kiểm kê trước và sau bằng `scripts/inventory/collect.py`. Kiểm tra chống tái tạo qua tối thiểu ba chu kỳ quan sát. Ghi phút thao tác và nguyên nhân chậm ở cấp lô.
4. Cất số liệu sự kiện UTC trong kho bằng chứng riêng. Sau mỗi lượt lưu ảnh GitHub PR/SHA, Argo Sync, dashboard, kiểm kê và bằng chứng quyền trước/sau. Che token và dữ liệu nhận dạng. Đặt tên ảnh theo RunId, RQ và mốc.
5. Tách thử lỗi trễ lịch, Argo gián đoạn, mất quyền, gia hạn đồng thời, PV Retain, State lock và Git cũ khỏi 18 lượt chính. Dự kiến hai lần mỗi loại trên nhóm 10 khi khả thi.
6. Đối chiếu OpenCost với CUR bằng tập chi phí cùng phạm vi. Ghi phần thiếu dữ liệu và mẫu số của mỗi phép tính.

## Thu thập và phân tích

- Tạo lượt chạy tại Thống kê thực nghiệm. Lưu mảng LabId của phản hồi yêu cầu cấp phát. Dùng `research/experiments/collect.py --help` để xuất CSV/JSON của lượt tự động. Lượt thủ công điền theo [từ điển](../research/datasets/DICTIONARY.md). Giữ token nghiên cứu trong biến môi trường của phiên.
- Dùng `python -m pip install -r research/requirements.txt`. Chạy `python research/analysis/analyze.py --observations observations.csv --source Aws --output research/results`, thêm `--security` và `--cost` khi có bằng chứng tương ứng.
- Phân tích mô tả theo lô và so sánh ghép cặp. Tỷ lệ 30 phút dùng mẫu số tất cả yêu cầu hợp lệ. Báo riêng ca sẵn sàng muộn. Công bố cả số mẫu, trung bình, trung vị và P95. Dữ liệu Demo bị loại khỏi đầu vào phân tích thật.
