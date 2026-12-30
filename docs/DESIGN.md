# AssetOps: thiết kế MVP

29/12/2026

AssetOps quản lý thiết bị cho một chuỗi phòng khám: ai chịu trách nhiệm, thiết bị ở đâu, còn dùng được không và kiểm định còn hạn không. Thiết kế gồm 12 bảng, một điểm khóa concurrency duy nhất là dòng `assets`.

## Phạm vi và quyết định

### Đã chắc chắn

- Một tổ chức, nhiều cơ sở, mỗi cơ sở nhiều phòng. Không multi-tenant.
- Bốn vai trò: Admin, Manager (quản lý tài sản tại một cơ sở), Technician, Employee.
- Không có mua sắm, kế toán, thanh toán, vật tư tiêu hao.
- Mỗi thông tin chỉ có một nơi lưu. Trạng thái nào tính ra được thì không lưu.
- Mọi nghiệp vụ ảnh hưởng đến khả năng sử dụng thiết bị đều cập nhật dòng `assets` trong cùng transaction.
- Chặn cấp phát khi quá hạn kiểm định là chính sách của sản phẩm, bật tắt theo từng quy tắc.

### Giả định, đổi được sau

- Mỗi Manager và Employee thuộc đúng một cơ sở. Technician làm việc ở mọi cơ sở.
- Thiết bị được cấp phát luôn có một người chịu trách nhiệm, kể cả khi đặt cố định trong phòng.
- Muốn điều chuyển thì phải thu hồi trước. Bên gửi tạo phiếu là thiết bị đã rời đi, không có bước duyệt riêng.
- Thiết bị hỏng hoặc quá hạn kiểm định vẫn được điều chuyển, vì có thể cần đưa đi sửa hoặc kiểm định.
- Mỗi thiết bị chỉ có một phiếu sửa chữa đang mở.
- Thiếu dữ liệu kiểm định thì cảnh báo, không chặn.

### Quyết định kỹ thuật cho khung dự án

- PostgreSQL dùng cùng major version **18** ở Docker Compose, Testcontainers và Neon. Luôn ghi rõ phiên bản, không dùng tag `latest`.
- Docker Compose dùng image `postgres:18`, volume mount vào `/var/lib/postgresql`, không phải `/var/lib/postgresql/data` như các bản trước 18.
- PostgreSQL local dùng cổng **5433** trên máy host, cấu hình qua `.env`, vì cổng 5432 đã có dự án khác dùng.
- Tên bảng và cột theo `snake_case` nhờ `EFCore.NamingConventions`, ghim bản **10.x** cho khớp EF Core 10, không dùng 11.x. SQL trong `CHECK` và partial index viết tay theo `snake_case`.
- Đăng nhập dùng `AddIdentityCore` và `IdentityUserContext`, không có bảng role. Vai trò chỉ nằm ở `users.role`.
- Tìm kiếm không phân biệt dấu nhờ extension `unaccent`, bật bằng migration. So khớp bằng `strpos` thay cho `LIKE`, nên `%` và `_` là chữ thường. Không dùng được index, chấp nhận với vài nghìn thiết bị.
- Các bảng của Identity đặt tên thủ công bằng `ToTable`: `users`, `user_claims`, `user_logins`, `user_tokens`.
- Khóa Data Protection lưu trong bảng kỹ thuật `data_protection_keys`, vì ổ đĩa trên Render mất sau mỗi lần deploy. Khóa không được mã hóa: ai đọc được database thì giả được cookie. Chấp nhận cho bản demo.

### Hạ tầng demo

| Phần | Nơi chạy |
| --- | --- |
| API | Render, web service miễn phí chạy Docker, vùng Singapore |
| Web | Render, static site |
| Database | Neon miễn phí, PostgreSQL 18, vùng Singapore |

- AssetOps nằm trong một workspace Render riêng, vì 750 giờ miễn phí mỗi tháng tính chung cho cả workspace.
- Không giữ API thức. API ngủ sau 15 phút không có request và mất khoảng 1 phút để dậy; web phải báo cho người dùng biết là đang chờ máy chủ khởi động.
- Render miễn phí không có pre-deploy command, nên container chạy migration trước rồi mới mở API. Migration lỗi thì container dừng, deploy thất bại và bản cũ vẫn chạy.
- Render và Neon đặt cùng khu vực, ưu tiên Singapore.
- Neon dùng hai biến môi trường: chuỗi pooled (địa chỉ có `-pooler`) cho API, chuỗi direct cho migration. Cả hai ở dạng Npgsql với `SSL Mode=VerifyFull`; chuỗi pooled thêm `No Reset On Close=true`, vì pooler không giữ phiên.
- Migration được kiểm tra mỗi lần API thức dậy. Thiếu chuỗi migration ở production thì API không khởi động.
- Dữ liệu mẫu gồm 2 cơ sở và 6 tài khoản, chỉ tạo khi database chưa có tài khoản nào và có đủ hai biến mật khẩu: một cho tài khoản demo, một cho Admin. Loại thiết bị mẫu xét riêng, thêm khi bảng đó còn trống. Hai mật khẩu phải khác nhau vì mật khẩu demo là công khai.
- `/health` chỉ kiểm tra API còn sống và là health check của Render. `/health/ready` kiểm tra thêm kết nối database, không dùng làm health check của Render để Neon được ngủ.
- Neon miễn phí chỉ khôi phục được trong 6 giờ gần nhất, nên backup bằng `pg_dump` trước migration lớn.
- Database miễn phí của Render không dùng, vì hết hạn sau 30 ngày.

Các điểm cần người có nghiệp vụ y tế xác nhận nằm ở mục cuối.

## Kiểm định, hiệu chuẩn, bảo trì và sửa chữa

Phòng khám chịu hai chế độ kiểm định khác nhau, và chế độ đo lường mới là phần gặp hằng ngày: huyết áp kế, máy điện tim và nhiệt kế nằm ở đó, không nằm trong danh mục của Bộ Y tế.

| Hoạt động | Mục đích | Kết quả | Lưu ở đâu |
| --- | --- | --- | --- |
| Kiểm định an toàn và tính năng kỹ thuật | Tổ chức kiểm định xác nhận thiết bị thuộc danh mục Bộ Y tế đạt yêu cầu | Đạt hoặc không đạt, có hạn | `inspection_records`, chế độ `MedicalSafety` |
| Kiểm định phương tiện đo | Xác nhận thiết bị đo đạt yêu cầu theo pháp luật đo lường | Đạt hoặc không đạt, có hạn | `inspection_records`, chế độ `Metrology` |
| Hiệu chuẩn | Xác định sai lệch của phép đo so với chuẩn; cơ sở tự đánh giá còn phù hợp không | Giấy hiệu chuẩn, kết luận của cơ sở | `inspection_records`, chế độ `Calibration` |
| Bảo trì định kỳ | Chăm sóc phòng ngừa theo hướng dẫn của hãng | Việc đã làm, chi phí | `maintenance_tickets`, loại `Preventive` |
| Sửa chữa | Khắc phục hỏng hóc | Nguyên nhân, cách sửa, mức độ sửa | `maintenance_tickets`, loại `Repair` |

Cách diễn đạt về hiệu chuẩn là cách hiểu chung, chưa đối chiếu với Luật Đo lường.

### Căn cứ đã đối chiếu

| Nội dung | Quy định | Ảnh hưởng đến thiết kế |
| --- | --- | --- |
| Danh mục Bộ Y tế | 6 loại: máy thở, máy gây mê kèm thở, dao mổ điện, lồng ấp trẻ sơ sinh, máy phá rung tim, máy thận nhân tạo ([Thông tư 05/2022](https://luatminhkhue.vn/danh-muc-trang-thiet-bi-y-te-phai-duoc-kiem-dinh-ve-an-toan.aspx)) | Quy tắc gắn với loại thiết bị, không áp cho mọi thiết bị |
| Lộ trình | Mua từ 01/7/2027: kiểm định theo quy trình. Mua trước đó: xong trước 01/01/2028 ([Thông tư 24/2026, Điều 3](https://datafiles.chinhphu.vn/cpp/files/vbpq/2026/7/24-byt.signed.pdf)) | Quy tắc có `enforced_from` và `legacy_due_on` |
| Khi nào phải kiểm định | Trước khi dùng, định kỳ và sau sửa chữa lớn; có trường hợp được miễn lần đầu ([Nghị định 98/2021, Điều 55 và 57](https://hethongphapluat.com/nghi-dinh-98-2021-nd-cp-ve-quan-ly-trang-thiet-bi-y-te/chuong-7)) | Ba lý do tạo việc: `Initial`, `Periodic`, `AfterRepair` |
| Không đạt | Không được tiếp tục dùng cho đến khi kiểm định lại đạt ([Nghị định 98/2021, Điều 58](https://hethongphapluat.com/nghi-dinh-98-2021-nd-cp-ve-quan-ly-trang-thiet-bi-y-te/chuong-7)) | Kết quả không đạt luôn chặn cấp phát, không cấu hình được |
| Chu kỳ máy thở | 12 tháng; giấy chứng nhận có ô “Hiệu lực đến ngày” ([Quyết định 4444/QĐ-BYT](https://thuvienphapluat.vn/van-ban/The-thao-Y-te/Quyet-dinh-4444-QD-BYT-2023-Tieu-chi-kiem-dinh-an-toan-May-tho-dung-trong-dieu-tri-nguoi-benh-592301.aspx)) | Hạn lấy từ giấy chứng nhận; chu kỳ chỉ dùng để gợi ý |
| Chu kỳ 5 loại còn lại | 12 tháng, theo [một tổ chức kiểm định](https://vnce.vn/danh-muc-thiet-bi-y-te-phai-kiem-dinh); chưa đọc từng quyết định gốc | Quy tắc mẫu để ở trạng thái `Draft` |
| Phương tiện đo | Huyết áp kế 12 tháng, máy điện tim 24 tháng, nhiệt kế y học tùy loại ([văn bản hợp nhất về phương tiện đo nhóm 2](https://datafiles.chinhphu.vn/cpp/files/vbpq/2026/9/23-vbhn-bkhcn.signed.pdf)) | Chế độ `Metrology` có trong MVP |

Hai chi tiết dễ sai khi code:

- “Trước ngày 01/01/2028” nghĩa là hạn cuối là **31/12/2027**.
- Kiểm định ngày 01/5/2021 với chu kỳ 12 tháng thì hết hạn ngày **30/4/2022**, tức là cộng 12 tháng rồi trừ 1 ngày.

Thiết bị bức xạ như máy X-quang còn chịu pháp luật năng lượng nguyên tử. MVP chưa mô hình hóa riêng nhóm này.

## Entities và quan hệ

Vị trí nằm ở `assets`, trách nhiệm nằm ở `assignments`, còn tuân thủ kiểm định được tính ra. Không thông tin nào lưu ở hai nơi.

```mermaid
erDiagram
  branches ||--o{ rooms : has
  branches ||--o{ assets : holds
  rooms |o--o{ assets : locates
  device_types ||--o{ assets : classifies
  device_types ||--o{ inspection_rules : has
  assets ||--o{ asset_events : logs
  assets ||--o{ assignments : has
  assets ||--o{ transfers : has
  assets ||--o{ maintenance_tickets : has
  assets ||--o{ inspection_tasks : needs
  assets ||--o{ inspection_records : has
  inspection_rules ||--o{ inspection_tasks : creates
  inspection_rules ||--o{ inspection_records : applies
  inspection_tasks |o--o{ inspection_records : results
```

Bảng thứ 12 là `users`, được tham chiếu từ `assignments`, `transfers`, `maintenance_tickets` và `asset_events` nên không có trong sơ đồ. Identity thêm ba bảng phụ `user_claims`, `user_logins`, `user_tokens`, không tính vào 12 bảng nghiệp vụ. Mọi bảng nghiệp vụ dùng khóa chính `uuid`. Ngày nghiệp vụ dùng `date`, thời điểm dùng `timestamptz`.

### Danh mục

| Bảng | Field thiết yếu |
| --- | --- |
| `branches` | `code`, `name`, `is_active` |
| `rooms` | `branch_id`, `code`, `name`, `is_storage`, `is_active` |
| `users` | Từ ASP.NET Core Identity, thêm `full_name`, `role`, `branch_id` (trống với Admin và Technician), `is_active` |
| `device_types` | `code`, `name`, `inspection_reviewed_at`, `inspection_reviewed_by` |

`inspection_reviewed_at` trống nghĩa là chưa ai xác nhận loại này có phải kiểm định hay không. Nhờ vậy hệ thống phân biệt được “không cần kiểm định” với “chưa biết”.

### Tài sản và bàn giao

| Bảng | Field thiết yếu |
| --- | --- |
| `assets` | `asset_code`, `public_id` (dùng cho QR), `name`, `device_type_id`, `manufacturer`, `model`, `serial_number`, `purchase_date`, `purchase_price`, `warranty_until`, `branch_id`, `room_id`, `lifecycle_status`, `condition`, `custody_state`, `updated_at`, `xmin` |
| `assignments` | `asset_id`, `responsible_user_id`, `assigned_by`, `assigned_at`, `returned_at`, `returned_by`, `note` |
| `transfers` | `asset_id`, `from_branch_id`, `to_branch_id`, `status`, `sent_by`, `sent_at`, `closed_by`, `closed_at`, `reason` |
| `asset_events` | `asset_id`, `type`, `actor_id`, `occurred_at`, `reason`, `ref_id`, `changes` (jsonb: trước và sau) |

Quy ước cho `assets`:

- Bắt buộc: `asset_code`, `public_id`, `name`, `device_type_id`, `branch_id`, `lifecycle_status`, `condition`, `custody_state`, `updated_at`. Các cột còn lại được trống, gồm `room_id` và `purchase_date`.
- `public_id` do hệ thống sinh, client không gửi lên.
- `asset_code` do Manager nhập, được trim và viết hoa trước khi lưu, duy nhất toàn hệ thống. Mã chỉ gồm chữ `A-Z` không dấu, số và các ký tự `.` `_` `/` `-`; ký tự phân cách chỉ nằm giữa hai phần chữ hoặc số, ví dụ `ECG-01`.

### Bảo trì và kiểm định

| Bảng | Field thiết yếu |
| --- | --- |
| `maintenance_tickets` | `asset_id`, `type`, `status`, `description`, `reported_by`, `technician_id`, `cause`, `resolution`, `repair_level` (`Minor`, `Major`), `cost`, `resolved_at`, `closed_at` |
| `inspection_rules` | `device_type_id`, `regime`, `status`, `interval_months`, `enforced_from`, `legacy_due_on`, `after_repair` (`None`, `MajorOnly`, `Any`), `lead_days`, `block_when_overdue`, `legal_basis`, `source_url`, `verified_by`, `verified_at` |
| `inspection_tasks` | `asset_id`, `rule_id`, `reason`, `due_on` (trống nghĩa là phải xong trước khi dùng), `status`, `source_ticket_id`, `dedup_key`, `cancel_reason` |
| `inspection_records` | `asset_id`, `rule_id`, `task_id`, `performed_on`, `result`, `valid_until`, `certificate_no`, `inspected_by_org`, `file_path`, `recorded_by` |

## Trạng thái và chuyển trạng thái

Tài sản có ba trục trạng thái được lưu và một trục được tính ra. Bốn trục độc lập, nên một máy có thể vừa đang giao, vừa hỏng.

### Asset

| Trục | Giá trị | Cách có |
| --- | --- | --- |
| `lifecycle_status` | `Active`, `Disposed` | Lưu |
| `condition` | `Operational`, `OutOfService` | Lưu |
| `custody_state` | `Available`, `Assigned`, `InTransfer` | Lưu |
| Tuân thủ kiểm định | 7 giá trị, xem mục Inspection | Tính khi đọc |

```mermaid
stateDiagram-v2
  [*] --> Available
  Available --> Assigned: cấp phát
  Assigned --> Available: thu hồi
  Available --> InTransfer: gửi chuyển
  InTransfer --> Available: nhận, từ chối hoặc hủy
  Available --> Disposed: thanh lý
  Disposed --> [*]
```

`Disposed` thuộc `lifecycle_status`; ba trạng thái còn lại thuộc `custody_state`.

“Đang sửa” không phải là giá trị của `condition`; nó suy ra từ phiếu sửa chữa `InProgress`. Chi tiết bên gửi và bên nhận chỉ nằm ở `transfers`.

### Assignment

| Từ | Đến | Ai | Điều kiện và tác động |
| --- | --- | --- | --- |
| Chưa có | Đang hiệu lực | Manager | Asset `Active`, `Available`, `Operational`, kiểm định không chặn. Người nhận và phòng thuộc cùng cơ sở |
| Đang hiệu lực | Đã trả | Manager | Luôn cho phép, kể cả khi hỏng hoặc quá hạn. Chọn phòng cất giữ |

Không cần cột trạng thái: `returned_at` trống là đang hiệu lực. Đổi phòng trong cùng cơ sở là thao tác riêng, không tạo assignment mới.

### Transfer

| Từ | Đến | Ai | Tác động lên asset |
| --- | --- | --- | --- |
| Chưa có | `InTransit` | Manager bên gửi | `Available` → `InTransfer`, xóa `room_id`, giữ `branch_id` cũ |
| `InTransit` | `Received` | Manager bên nhận | `branch_id` mới, chọn phòng, về `Available` |
| `InTransit` | `Rejected` | Manager bên nhận | Về `Available` ở cơ sở gửi, bắt buộc lý do |
| `InTransit` | `Cancelled` | Manager bên gửi | Về `Available` ở cơ sở gửi, bắt buộc lý do |

### Maintenance

| Từ | Đến | Ai | Điều kiện và tác động |
| --- | --- | --- | --- |
| Chưa có | `Open` | Mọi vai trò | Nếu báo “không an toàn” thì asset chuyển `OutOfService` ngay |
| `Open` | `InProgress` | Technician được giao | Phải có `technician_id`; Manager là người giao việc |
| `InProgress` | `Resolved` | Technician được giao | Ghi nguyên nhân, cách sửa, chi phí, `repair_level`. Nếu quy tắc yêu cầu thì tạo task `AfterRepair` trong cùng transaction |
| `Resolved` | `Closed` | Manager | Asset về `Operational` |
| `Resolved` | `InProgress` | Manager | Chưa đạt, làm lại. Nếu đã có kết quả kiểm định sau sửa thì không mở lại mà tạo phiếu mới |
| `Open`, `InProgress` | `Cancelled` | Manager | Bắt buộc lý do và chọn lại `condition` |

Trạng thái `Assigned` được bỏ vì trùng ý nghĩa với việc đã có `technician_id`.

### Inspection

Task là việc cần làm, record là bằng chứng. Task chỉ đi `Open` → `Completed` hoặc `Open` → `Cancelled`.

- Record `Passed` đóng các task `Open` cùng asset và quy tắc. Riêng task `AfterRepair` chỉ đóng khi ngày kiểm định không sớm hơn ngày sửa xong.
- Record `Failed` giữ task ở `Open` để kiểm định lại.
- Record `Exempt` dùng cho thiết bị được miễn kiểm định lần đầu, bắt buộc ghi căn cứ.
- Hủy task không làm thiết bị trở thành hợp lệ. Hủy task `AfterRepair` cần Admin.

Tuân thủ được tính cho từng quy tắc `Active`, xét từ trên xuống và lấy dòng đầu tiên đúng. Asset nhận kết quả nặng nhất trong các quy tắc.

| Giá trị | Khi nào | Chặn cấp phát |
| --- | --- | --- |
| `Failed` | Kết quả gần nhất là không đạt | Luôn chặn |
| `RequiredBeforeUse` | Có task `AfterRepair` đang mở, hoặc mua từ `enforced_from` mà chưa có kết quả | Luôn chặn |
| `Overdue` | Đã qua hạn | Theo `block_when_overdue` |
| `Unknown` | Thiếu ngày mua, hạn hoặc cấu hình; hoặc loại thiết bị chưa được rà soát | Chỉ cảnh báo |
| `Pending` | Chưa từng kiểm định nhưng chưa tới `legacy_due_on` | Không |
| `Valid` | Kết quả đạt và còn hạn | Không |
| `NotRequired` | Loại thiết bị đã rà soát và không có quy tắc `Active` | Không |

Chặn cấp phát không ngăn được thiết bị đang nằm trong phòng tiếp tục hoạt động. Vì vậy trang QR phải hiện cảnh báo rõ khi giá trị là `Failed`, `RequiredBeforeUse` hoặc `Overdue`, và bảng tổng quan liệt kê các máy này.

Quy tắc đi `Draft` → `Active` → `Retired`. Chỉ Admin kích hoạt được, và phải có căn cứ cùng người xác minh.

## Business invariants

Mười hai điều kiện dưới đây phải luôn đúng sau mỗi transaction.

1. Asset `Assigned` khi và chỉ khi có đúng một assignment đang hiệu lực.
2. Asset `InTransfer` khi và chỉ khi có đúng một transfer `InTransit`.
3. Asset không bao giờ vừa được giao vừa đang chuyển.
4. Phòng của asset luôn thuộc cơ sở của asset. Khi đang chuyển, `room_id` trống.
5. `branch_id` chỉ đổi khi bên nhận xác nhận.
6. Asset `Disposed` không còn assignment, transfer hay phiếu sửa chữa mở, và không nhận nghiệp vụ mới.
7. Asset `OutOfService`, `Failed` hoặc `RequiredBeforeUse` không được cấp phát.
8. Mỗi thay đổi nghiệp vụ có ít nhất một `asset_events` trong cùng transaction. Bảng này chỉ thêm, không sửa, không xóa.
9. Hệ thống không tự điền hạn kiểm định. Nó gợi ý từ chu kỳ, còn người dùng xác nhận theo giấy chứng nhận.
10. Chỉ quy tắc `Active` mới sinh task và ảnh hưởng đến việc chặn.
11. Không khóa được tài khoản còn assignment đang hiệu lực.
12. Quyền theo cơ sở được xét từ dữ liệu trong database, không từ `branch_id` do client gửi.

## Constraints, indexes và concurrency

Concurrency token trên `assets` là lớp chính, unique index là lớp dự phòng. Cần cả hai, vì unique index không chặn được cấp phát đụng điều chuyển.

### Quy tắc ghi

- Mọi nghiệp vụ đều gán `assets.updated_at`, kể cả khi không cột nào khác đổi. Nếu asset không có thay đổi, EF Core không sinh `UPDATE` và token không được kiểm tra.
- Ví dụ cần quy tắc này: ghi kết quả `Failed` cùng lúc với cấp phát. Không chạm vào asset thì cả hai đều commit.
- `xmin` map vào thuộc tính `uint` có `[Timestamp]`, theo [tài liệu Npgsql](https://www.npgsql.org/efcore/modeling/concurrency.html).
- Một lần `SaveChanges` cho mỗi nghiệp vụ, nên không cần tự mở transaction.
- Sai trạng thái, `DbUpdateConcurrencyException` và lỗi unique `23505` trên các index nghiệp vụ đều trả 409 kèm mã lỗi. Không tự thử lại.
- Form sửa thông tin asset gửi kèm version đã đọc, để không ghi đè thay đổi của người khác.

### Unique

```sql
CREATE UNIQUE INDEX ux_assignments_active
  ON assignments (asset_id) WHERE returned_at IS NULL;

CREATE UNIQUE INDEX ux_transfers_open
  ON transfers (asset_id) WHERE status = 'InTransit';

CREATE UNIQUE INDEX ux_tickets_open_repair
  ON maintenance_tickets (asset_id)
  WHERE type = 'Repair' AND status IN ('Open', 'InProgress', 'Resolved');

CREATE UNIQUE INDEX ux_rules_active
  ON inspection_rules (device_type_id, regime) WHERE status = 'Active';

CREATE UNIQUE INDEX ux_tasks_dedup
  ON inspection_tasks (dedup_key);
```

Thêm unique thường cho `assets.asset_code`, `assets.public_id`, `branches.code`, `device_types.code` và `rooms (branch_id, code)`.

### Foreign key và check

| Bảng | Ràng buộc |
| --- | --- |
| `users` | `Manager` và `Employee` phải có `branch_id`; `Admin` và `Technician` phải để trống `branch_id` |
| `assets` | FK kép `(room_id, branch_id)` → `rooms (id, branch_id)`, cần unique trên `rooms (id, branch_id)` |
| `assets` | `Disposed` thì `custody_state` phải là `Available`; `InTransfer` thì `room_id` phải trống |
| `assets` | `asset_code ~ '^[A-Z0-9]+([._/-][A-Z0-9]+)*$'`; `purchase_price >= 0` nếu có |
| `device_types` | `inspection_reviewed_at` và `inspection_reviewed_by` cùng có hoặc cùng trống |
| `assignments` | `returned_at >= assigned_at` |
| `transfers` | `from_branch_id <> to_branch_id`; `closed_at` trống khi và chỉ khi `InTransit` |
| `maintenance_tickets` | `InProgress`, `Resolved`, `Closed` phải có `technician_id`; `cost >= 0` |
| `inspection_rules` | `interval_months > 0` nếu có; `Active` phải có `legal_basis`, `verified_by`, `verified_at` |
| `inspection_records` | `valid_until >= performed_on` nếu có |

Cột trạng thái lưu dạng text với `CHECK`, dễ đọc và dễ migrate hơn enum của PostgreSQL.

### Index để đọc

- `assets (branch_id, custody_state)`, `assets (device_type_id)`
- `asset_events (asset_id, occurred_at DESC)`
- `transfers (to_branch_id) WHERE status = 'InTransit'`
- `maintenance_tickets (technician_id, status)`
- `inspection_records (asset_id, rule_id, performed_on DESC)`
- `inspection_tasks (due_on) WHERE status = 'Open'`

### Job kiểm định

Job chạy một lần khi API khởi động và mỗi ngày theo giờ `Asia/Ho_Chi_Minh`, xét từng cặp asset `Active` và quy tắc `Active`. Nếu API đang ngủ thì lượt hằng ngày bị bỏ qua, và lượt chạy khi khởi động sẽ bù lại.

1. Đã có record `Passed` hoặc `Exempt`: hạn là `valid_until` của record gần nhất.
2. Chưa có, mua từ `enforced_from`: tạo task phải xong trước khi dùng.
3. Chưa có, mua trước `enforced_from`: hạn là `legacy_due_on`.
4. Thiếu dữ liệu ở bất kỳ bước nào: không tạo task, asset hiện `Unknown` kèm lý do.
5. Tạo task khi hạn trừ `lead_days` đã tới.

| Lý do | `dedup_key` |
| --- | --- |
| `Initial` | `initial:{asset}:{rule}` |
| `Periodic` | `periodic:{asset}:{rule}:{record gần nhất}` |
| `AfterRepair` | `repair:{asset}:{rule}:{ticket}` |

Job dùng `INSERT ... ON CONFLICT (dedup_key) DO UPDATE` và chỉ sửa `due_on` của task còn `Open`. Khóa không chứa ngày, nên khi quy định dời hạn thì task cũ được cập nhật thay vì sinh thêm. Task đã hủy cũng không bị tạo lại.

## Use case và API

Mỗi nghiệp vụ là một endpoint hành động riêng. Không có endpoint nào cho sửa thẳng trạng thái.

| Nhóm | Endpoint | Vai trò |
| --- | --- | --- |
| Đăng nhập | `POST /auth/login`, `POST /auth/logout`, `GET /me` | Mọi người |
| Danh mục | `GET /branches`, `/rooms`, `/device-types` | Đã đăng nhập; phòng theo phạm vi cơ sở |
| Danh mục | CRUD `/branches`, `/rooms`, `/users`, `/device-types` | Admin |
| Tài sản | `GET /assets`, `GET /assets/{id}`, `GET /assets/{id}/events` | Theo phạm vi cơ sở |
| Tài sản | `POST /assets`, `PUT /assets/{id}` | Manager |
| Tài sản | `GET /assets/by-code/{publicId}` (đích của QR) | Đã đăng nhập |
| Tài sản | `POST /assets/{id}/relocate` | Manager |
| Tài sản | `POST /assets/{id}/dispose` | Admin |
| Bàn giao | `POST /assets/{id}/assign`, `POST /assets/{id}/return` | Manager |
| Điều chuyển | `POST /assets/{id}/transfers`, `POST /transfers/{id}/cancel` | Manager bên gửi |
| Điều chuyển | `POST /transfers/{id}/receive`, `POST /transfers/{id}/reject` | Manager bên nhận |
| Điều chuyển | `GET /transfers?direction=incoming` | Manager |
| Bảo trì | `POST /assets/{id}/tickets` | Mọi người |
| Bảo trì | `GET /tickets`, `POST /tickets/{id}/start`, `POST /tickets/{id}/resolve` | Technician được giao |
| Bảo trì | `POST /tickets/{id}/assign`, `/close`, `/reopen`, `/cancel` | Manager |
| Kiểm định | CRUD `/inspection-rules`, `POST /inspection-rules/{id}/activate` | Admin |
| Kiểm định | `GET /inspection-tasks`, `POST /inspection-tasks/{id}/cancel` | Manager |
| Kiểm định | `POST /assets/{id}/inspection-records` | Manager |
| Tổng quan | `GET /dashboard` | Admin, Manager |

Khi đăng nhập, `role` và `branch_id` được thêm vào claims của cookie. Mỗi request vẫn đọc `role`, `branch_id` và `is_active` từ database và quyết định quyền theo giá trị đó, không chỉ tin cookie. Nhờ vậy đổi vai trò, đổi cơ sở hoặc khóa tài khoản có hiệu lực ngay ở request tiếp theo. Tài khoản đã khóa nhận 401.

Phiên đăng nhập:

- Cookie `HttpOnly`, `Secure`, `SameSite=Lax`, không đặt `Domain`, hết hạn sau 8 giờ không dùng (sliding expiration). Ở production tên cookie có tiền tố `__Host-` để subdomain khác không ghi đè được.
- Mỗi request so `security_stamp` trong cookie với database. Lệch thì trả 401, nên đổi mật khẩu làm mọi cookie cũ hết hiệu lực.
- Đăng xuất chỉ xóa cookie trên trình duyệt; cookie đã bị sao chép trước đó vẫn dùng được đến khi hết hạn hoặc đổi mật khẩu.
- Chống CSRF: request không phải `GET`, `HEAD`, `OPTIONS` phải có `Origin` nằm trong `Cors:AllowedOrigins`, kể cả đăng nhập và đăng xuất; sai hoặc thiếu thì trả 403 `ORIGIN_NOT_ALLOWED`. Chỉ dùng `SameSite=Lax` là chưa đủ, vì các trang khác cùng tên miền gốc vẫn được gửi cookie.
- Sai mật khẩu 5 lần thì khóa tạm 15 phút, không ảnh hưởng phiên đang mở. Tài khoản demo tắt khóa tạm (`lockout_enabled = false`), vì mật khẩu công khai nên ai cũng có thể cố tình khóa chúng.
- Sai tên, sai mật khẩu và đang bị khóa tạm nhận cùng một thông báo. Chỉ người nhập đúng mật khẩu mới biết tài khoản đã bị vô hiệu hóa.
- Mọi endpoint mặc định cần đăng nhập, trừ `/health`, `/health/ready` và `/auth/login`.

Trên web:

- Mở trang thì web gọi `/me` trước. Chưa đăng nhập thì chuyển sang trang đăng nhập, đăng nhập xong quay lại đúng trang cũ.
- Chờ quá 3 giây thì báo máy chủ đang khởi động. Không kết nối được thì tự thử lại trong 2 phút rồi mới báo lỗi. Riêng yêu cầu đăng nhập không tự gửi lại, vì có thể bị tính là nhập sai nhiều lần.
- Quay lại tab thì web hỏi lại `/me`, nên hết phiên hoặc bị khóa sẽ về trang đăng nhập.
- Menu chỉ có những trang đã dùng được và ẩn theo vai trò. Đây chỉ là hiển thị; quyền do API quyết định.

Quy tắc cho API tài sản:

- Manager tạo asset ở cơ sở của mình, `branchId` gửi lên bị bỏ qua. Admin bắt buộc chọn cơ sở.
- `PUT` chỉ sửa thông tin mô tả, gồm cả `asset_code`. Client gửi kèm `version` đã đọc; API so với chính giá trị đó, vì version vừa đọc lại từ database thì luôn khớp.
- `relocate` chỉ đổi phòng trong cùng cơ sở, cho phép cả khi đang `Assigned`. Asset `InTransfer` hoặc `Disposed` trả 409 `INVALID_TRANSITION`.
- Dữ liệu gửi lên không làm đổi gì thì không ghi, không tạo sự kiện và giữ nguyên version. `asset_events.changes` chỉ gồm trường đã đổi.
- `purchase_price` chỉ trả về cho Admin và Manager, kể cả trong lịch sử. Vai trò khác vẫn thấy có sự kiện, nhưng không thấy trường giá.
- Danh sách và lịch sử phân trang: mặc định 20 dòng, quá 100 thì trả 400. Lịch sử xếp mới nhất trước.
- Dữ liệu sai trả 400 `VALIDATION_FAILED`, kèm `errors` theo tên trường.

Asset ngoài phạm vi trả 404, để không lộ là nó tồn tại. Bên nhận của transfer `InTransit` được xem asset dù nó chưa thuộc cơ sở mình. Admin làm được mọi việc của Manager.

Lỗi 409 dùng `ProblemDetails` kèm `code`: `ASSET_NOT_AVAILABLE`, `CONCURRENT_UPDATE`, `ASSET_OUT_OF_SERVICE`, `INSPECTION_BLOCKED`, `INVALID_TRANSITION`, `REPAIR_ALREADY_OPEN`, `ASSET_CODE_TAKEN`.

## Acceptance tests

Chạy trên PostgreSQL thật bằng Testcontainers, không dùng provider in-memory. Ngày hiện tại lấy qua `TimeProvider` để test đặt được ngày.

### Concurrency

| Mã | Tình huống | Kết quả |
| --- | --- | --- |
| C1 | 20 request cấp phát cùng một asset | 1 thành công, 19 nhận 409; 1 assignment; 1 sự kiện cấp phát |
| C2 | Hai `DbContext` cùng đọc một asset, một bên cấp phát, một bên gửi chuyển, lần lượt lưu | Bên lưu sau bị `DbUpdateConcurrencyException`; chỉ một nghiệp vụ tồn tại |
| C3 | Ghi `Failed` và cấp phát, xen kẽ như C2 | Chỉ một bên commit |
| C4 | Bên nhận xác nhận cùng lúc bên gửi hủy | Chỉ một bên thành công; cơ sở của asset khớp với bên thắng |

C1 chưa đủ để chứng minh token hoạt động, vì unique index cũng làm test này đạt. C2 ép đúng thứ tự xen kẽ nên mới kiểm tra được token. Hãy thử gỡ `[Timestamp]`: C2 phải thất bại.

### Kiểm định

| Mã | Tình huống | Kết quả |
| --- | --- | --- |
| I1 | Chạy job 2 lần liên tiếp, rồi 2 job song song | Đúng 1 task |
| I2 | Hủy task rồi chạy lại job | Không sinh task mới; asset vẫn `Overdue` nếu đã quá hạn |
| I3 | Admin đổi `legacy_due_on` rồi chạy lại job | Vẫn 1 task, `due_on` là ngày mới |
| I4 | Asset thiếu `purchase_date`, chưa có record | Không có task; `Unknown` kèm lý do |
| I5 | Quy tắc còn `Draft` | Không có task, không chặn |
| I6 | Mua 30/6/2027 và mua 01/7/2027, cùng quy tắc `MedicalSafety` | Máy đầu có hạn 31/12/2027; máy sau `RequiredBeforeUse` |
| I7 | Kiểm định 01/5/2027, chu kỳ 12 tháng | Gợi ý hạn 30/4/2028; ngày 30/4 còn `Valid`, ngày 01/5 là `Overdue` |
| I8 | Quá hạn, lần lượt bật và tắt `block_when_overdue` | Bật: 409 `INSPECTION_BLOCKED`. Tắt: cấp phát được, có cảnh báo |
| I9 | Sửa `Major` xong, rồi nhập giấy chứng nhận có ngày trước ngày sửa | Task `AfterRepair` vẫn mở, vẫn chặn |

### Bàn giao, sửa chữa và phân quyền

| Mã | Tình huống | Kết quả |
| --- | --- | --- |
| B1 | Chuyển A → B, B xác nhận | Trước xác nhận: cơ sở A, `InTransfer`. Sau: cơ sở B, `Available`, có phòng |
| B2 | B từ chối | Về A, `Available`, có lý do trong lịch sử |
| B3 | Gán phòng của cơ sở B cho asset cơ sở A bằng SQL trực tiếp | Database từ chối |
| M1 | Báo hỏng “không an toàn” rồi cấp phát | 409 `ASSET_OUT_OF_SERVICE` |
| M2 | Hai người cùng báo hỏng một máy | Một phiếu; người sau nhận 409 kèm mã phiếu đang mở |
| P1 | Manager cơ sở A gọi API với asset cơ sở B | 404, dữ liệu không đổi |
| P2 | Employee gọi `assign` | 403 |
| P3 | Manager bên gửi tự xác nhận nhận | Bị từ chối |
| P4 | Manager hoặc Employee lấy danh sách thiết bị | Chỉ có thiết bị của cơ sở mình, xếp theo `asset_code`; tổng số cũng chỉ tính các thiết bị đó |
| P5 | Admin hoặc Technician lấy danh sách và chi tiết | Thấy thiết bị của mọi cơ sở |
| P6 | Chuyển Manager sang cơ sở khác khi cookie còn hạn | Request tiếp theo thấy dữ liệu cơ sở mới, không còn thấy cơ sở cũ |
| P7 | Thiếu `branch_id`, hoặc vai trò không thuộc 4 vai trò | Không thấy thiết bị nào |

### Tài sản và danh mục

| Mã | Tình huống | Kết quả |
| --- | --- | --- |
| A1 | Manager tạo asset, có hoặc không gửi `branchId` khác; Admin không chọn cơ sở | Asset của Manager luôn thuộc cơ sở mình; Admin nhận 400 |
| A2 | Employee, Technician tạo, sửa, đổi phòng | 403, dữ liệu không đổi |
| A3 | Tạo, sửa, đổi phòng; và khi sự kiện không lưu được | Mỗi lần đúng một sự kiện, chỉ gồm trường đã đổi; sự kiện lỗi thì asset cũng không đổi |
| A4 | Gửi lại dữ liệu y hệt | Không có sự kiện, version giữ nguyên |
| A5 | Client đọc, người khác lưu, client gửi version cũ | 409 `CONCURRENT_UPDATE` |
| A6 | Người khác lưu xen giữa lúc API đọc và lưu | 409 `CONCURRENT_UPDATE`, không có sự kiện |
| A7 | Trùng mã, kể cả khác hoa thường | 409 `ASSET_CODE_TAKEN`, không có sự kiện |
| A8 | `PUT` kèm cơ sở, phòng, trạng thái | Các cột đó không đổi |
| A9 | Phòng của cơ sở khác, phòng không tồn tại | Cùng một lỗi 400 |
| A10 | Sửa, đổi phòng khi `Disposed`, `InTransfer`, `Assigned` | Theo quy tắc ở trên |
| A11 | Bốn vai trò xem danh sách, chi tiết, lịch sử | Chỉ Admin và Manager thấy giá mua |
| A12 | Tìm "may dien tim", "đèn mổ", `%`, `_`; các bộ lọc | Không phân biệt dấu và hoa thường; ký tự đặc biệt là chữ thường |
| A13 | Phân trang | Không sót, không trùng; ngoài giới hạn trả 400 |
| A14 | Manager gọi mọi endpoint của asset cơ sở khác | 404 giống hệt asset không tồn tại |
| A15 | Dữ liệu sai hoặc thiếu | 400, chỉ đúng trường sai |
| A16 | Xem chi tiết | Có tên loại, cơ sở, phòng và version |
| A17 | Xem lịch sử | Mới nhất trước, có tên người thực hiện, có phân trang |
| D1 | Bốn vai trò đọc danh mục | Mọi người thấy cơ sở và loại thiết bị; phòng theo phạm vi |
| D2 | Database đã có tài khoản nhưng chưa có loại thiết bị | Khởi động thì được thêm, đúng một lần |

### Đăng nhập và khởi động

| Mã | Tình huống | Kết quả |
| --- | --- | --- |
| L1 | Đăng nhập đúng | 200; cookie đúng các cờ ở trên; `/me` trả đúng người và cơ sở |
| L2 | Sai mật khẩu, hoặc tên không tồn tại | 401, cùng một thông báo |
| L3 | Tài khoản đã khóa | 401 |
| L4 | Chưa đăng nhập | 401 dạng JSON, không redirect |
| L5 | Khóa tài khoản khi cookie còn hạn | Request tiếp theo nhận 401 |
| L6 | Đổi vai trò khi cookie còn hạn | Request tiếp theo theo vai trò mới; thiếu quyền nhận 403 dạng JSON |
| L7 | Ghi dữ liệu với `Origin` lạ hoặc thiếu | 403 `ORIGIN_NOT_ALLOWED` |
| L8 | API khởi động lại | Cookie cũ vẫn dùng được |
| L9 | Admin sai mật khẩu 5 lần | Khóa tạm 15 phút; phiên đang mở không bị ảnh hưởng |
| L10 | Khởi động 2 lần với dữ liệu mẫu | Không trùng; mật khẩu thiếu, yếu hoặc giống nhau thì API không khởi động và không để lại dữ liệu |
| L11 | Database tắt | `/health` 200, `/health/ready` 503 |
| L12 | Tài khoản demo sai mật khẩu 5 lần | Vẫn đăng nhập được |
| L13 | Đổi mật khẩu | Cookie cũ nhận 401 |
| L14 | Không dùng quá 8 giờ | 401; còn dùng thì được gia hạn |
| L15 | Đăng xuất | Request tiếp theo nhận 401 |
| L16 | Thiếu chuỗi kết nối hoặc migration lỗi ở production | API không mở cổng |
| L17 | Endpoint ném lỗi chưa xử lý ở production | 500 dạng ProblemDetails, có header CORS, không lộ nội dung exception |
| L18 | Đã đăng nhập, rồi database tắt | Kèm cookie, `/health` vẫn 200 và `/health/ready` trả 503 |

Sau mỗi test, chạy một truy vấn kiểm tra invariant 1 và 2: số asset lệch giữa `custody_state` và bảng nghiệp vụ phải bằng 0.

## Cần xác minh với người có nghiệp vụ y tế

Không câu nào chặn tuần 1. Câu 1 đến 5 cần có trả lời trước khi làm phần kiểm định.

- [ ] Phòng khám mục tiêu thực sự có thiết bị nào trong 6 loại của Bộ Y tế, và bao nhiêu phương tiện đo?
- [ ] Chu kỳ và hiệu lực hiện tại của quyết định gốc cho từng loại, ngoài máy thở?
- [ ] Thiết bị được miễn kiểm định lần đầu thì mốc định kỳ tính từ ngày nào?
- [ ] Ai quyết định một lần sửa là sửa chữa lớn: kỹ thuật viên, quản lý hay hãng?
- [ ] Quá hạn thì thực tế phòng khám ngừng dùng ngay hay có thời gian chờ?
- [ ] Người chịu trách nhiệm thiết bị trong phòng là bác sĩ, điều dưỡng trưởng hay quản lý cơ sở?
- [ ] Cơ sở có cho mượn thiết bị tạm thời, cần hạn trả không?
- [ ] Có cần theo dõi máy X-quang ngay từ bản đầu không?

## Việc của tuần 1

Tuần 1 chỉ dựng khung và đưa lên server, chưa làm nghiệp vụ.

- [ ] Repo gồm một project API, một project test và app React
- [ ] Docker Compose chạy PostgreSQL 18 trên local ở cổng 5433; API và web chạy trực tiếp để dễ debug
- [ ] Migration đầu tiên: `branches`, `rooms`, `users`, `device_types`, `assets`
- [ ] Một integration test chạy trên Testcontainers: FK kép chặn gán phòng sai cơ sở (B3)
- [ ] GitHub Actions build và test; Render tự deploy khi CI đạt trên nhánh `main`
- [ ] Trang web trên Render, dùng tên miền riêng, gọi được `/health`; `/health/ready` có kiểm tra database thêm ở tuần 2, khi tạo database trên Neon
