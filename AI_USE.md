# Khai báo sử dụng AI

## Công cụ và phạm vi

Nhóm dùng OpenAI Codex để rà soát nhận xét của giảng viên, đối chiếu đề cương với mã nguồn và báo cáo, nhập nội dung ZIP vào Git, bổ sung README và quy tắc loại tệp, rồi chạy lại các bộ kiểm thử có sẵn. Ngày 18/12/2026, Codex hỗ trợ chỉnh `scripts/testing/kind_gitops.py` để chờ Argo CD xác nhận từng lần refresh, đối chiếu Namespace, PV và đối tượng neo, chạy lại Demo và Kind, đóng gói bằng chứng và soạn bản chỉnh báo cáo cùng tài liệu ôn vấn đáp. Commit do Codex thực hiện ghi tác giả OpenAI Codex.

## Kiểm tra lại

| Người kiểm tra | Nội dung và cách kiểm tra |
|---|---|
| Nguyễn Phương Đông, nhóm trưởng | Đối chiếu README với đề cương và báo cáo. Kiểm tra phạm vi kết quả Demo và Kind trước khi xác nhận bản nộp. |
| Võ Đức Hiếu, thành viên | Kiểm tra thay đổi qua pull request, làm theo lệnh README trên bản clone mới và kiểm tra trạng thái GitHub Actions. |

Bảng ghi người phụ trách rà soát trước khi nộp. Việc xác nhận của từng thành viên thể hiện qua review hoặc commit bằng tài khoản của mình. Các kiểm tra của Codex được ghi trong [PROGRESS.md](PROGRESS.md).

Tài liệu này ghi các hoạt động có bằng chứng trong lần chuẩn bị nộp lại. Tệp ZIP được nhập theo một snapshot, nên từng thành viên cần xác nhận phần tự viết và phần được AI hỗ trợ ở các giai đoạn trước. Kết quả chạy tự động và phần kiểm tra do sinh viên xác nhận được ghi theo nguồn tương ứng.
