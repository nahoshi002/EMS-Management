# ADR-0008 · Duyệt theo cấp quản lý và "Đang chờ ai"

- **Trạng thái:** Đã chốt (chủ dự án, 2026-11-28)
- **Phạm vi:** quy trình duyệt dùng chung SYS (mọi loại hồ sơ), ORG (người phụ trách chi nhánh)

## Bối cảnh

Người dùng trình văn bản nhưng không tìm thấy ở **Việc cần duyệt**.

**Nguyên nhân:** trên DB dev, quy trình văn bản đang bật do một script kiểm thử tạo ra. Quy trình đó giao duyệt cho tài khoản thử. Người trình không có cách nào biết hồ sơ đang nằm ở ai.

Chủ dự án yêu cầu thêm:
- Chọn được người duyệt **theo vai trò và theo cấp**: trưởng khoa/phòng, trưởng đơn vị (cấp trên / cấp cao nhất), trưởng chi nhánh.
- Số cấp tùy loại hồ sơ.
- Cấp dưới duyệt xong mới chuyển lên cấp trên, cho tới khi hoàn thành.

Hiện trạng:
- Sổ 06: `Branch` không có người phụ trách; `Department` có người phụ trách và đơn vị cha.
- NV-02 đã có các nguồn người duyệt Role / DepartmentManager / Users; bước tuần tự theo `order`; điều kiện `minAmount`.

## Quyết định

| Phần | Cách làm |
| --- | --- |
| Nguồn người duyệt mới | `ManagerLevel` với `level` = `Unit` (trưởng khoa/phòng), `Parent` (đơn vị cha gần nhất **có** người phụ trách), `Top` (đơn vị gốc), `Branch` (trưởng chi nhánh). Tính từ đơn vị công tác chính của người trình; **chốt lúc trình** như các nguồn khác. |
| Bỏ qua cấp trùng người | Một cấp quản lý bị bỏ qua nếu người được xác định là **chính người trình**, hoặc **đã là người duyệt ở cấp quản lý trước đó**. Bỏ qua hết thì giữ chờ, như khi thiếu người duyệt (FR-SYS-004). |
| Số cấp theo loại | Bước có `categories` chỉ áp dụng khi loại hồ sơ nằm trong danh sách (không phân biệt hoa thường), cách làm giống `minAmount`. `WorkflowResourceSnapshot.Category` do phân hệ nguồn cung cấp; văn bản dùng mã loại văn bản. |
| Trưởng chi nhánh | Bảng mở rộng `Organization.Branch_Manager` (ngoài sổ 06), 1–1 với chi nhánh. Migration `BranchManager`, script `deploy/sql/02_Organization.sql`. |
| "Ký" ở mỗi cấp | Hiểu là **duyệt trên EMS**. Ký số SmartCA vẫn làm sau khi duyệt xong (ADR-0007). |
| "Đang chờ ai" | `GET /api/v1/Workflow_Instance/Progress?Resource_Type=&Resource_ID=` trả các bước, trạng thái từng bước và **tên** người được giao. Ai đọc được hồ sơ (`IResourceAccessProvider`) hoặc là người trình / người được giao thì xem được. Web có component `WorkflowProgress`, gắn vào chi tiết văn bản trước. |
| Trình soạn | Có thêm "Theo cấp quản lý" + chọn cấp, ô "Chỉ áp dụng cho loại", nút "Mẫu: duyệt theo cấp" (1–4 cấp). |

## Hệ quả

- Quy trình đã kích hoạt trước đây vẫn chạy như cũ; `DepartmentManager` giữ nguyên, tương đương `ManagerLevel/Unit`.
- Muốn dùng cấp chi nhánh, quản trị phải đặt người phụ trách cho từng chi nhánh.
- Script kiểm thử và E2E **không được để lại quy trình đang bật** trên DB dùng chung. E2E `workflow-levels` tạm thay quy trình văn bản, rồi khôi phục ở `finally`.
- Các drawer khác có nút "Trình" (đơn nghỉ, nhân viên, ngân sách…) sẽ gắn `WorkflowProgress` theo cùng mẫu ở các đợt sau.

## Bổ sung 2026-11-28 · Trưởng / Phó theo chức danh

**Bối cảnh:** mỗi đơn vị có trưởng và phó. Trước đây chỉ dùng một "người phụ trách" cho mỗi đơn vị. Chủ dự án đã chốt:
- lãnh đạo xác định **theo chức danh**;
- giao cho **trưởng**, phó chỉ nhận khi trưởng vắng;
- lãnh đạo tự trình thì **duyệt luôn**, trừ các loại hồ sơ yêu cầu trình lên cấp cao hơn.

| Phần | Cách làm |
| --- | --- |
| Vai trò chức danh | Bảng mở rộng `Organization.Position_Leadership` (Position_ID duy nhất, Role = `Head` / `Deputy` / trống). Migration `PositionLeadership`, script `deploy/sql/02_Organization.sql`. API `GET /Position/Leadership`, `PUT /Position/{id}/Leadership`; màn **Chức danh** có cột "Vai trò lãnh đạo". |
| Trưởng của một đơn vị | Nhân viên **đang làm việc**, có phân công còn hiệu lực hôm nay (chính hoặc kiêm nhiệm) ở đơn vị đó, vào chức danh vai trò Trưởng. Chức danh dùng chung cho nhiều đơn vị được, vì đơn vị lấy theo phân công. Không có ai thì dùng **người phụ trách** (`Manager_Employee_ID`) như trước, nên dữ liệu cũ vẫn chạy. |
| Phó | Nhân viên giữ chức danh vai trò Phó ở đơn vị. |
| Giao bước (Unit / Parent / Top, và `DepartmentManager`) | Trưởng có mặt → giao trưởng (nhiều trưởng thì giao tất cả, một người duyệt là xong). Trưởng **vắng** → giao **mọi phó**, một người duyệt là xong bước. Vắng khi: không có trưởng, trưởng không có tài khoản hoạt động, hoặc trưởng có **đơn nghỉ đã duyệt phủ ngày trình**. Vắng và không có phó → giữ chờ người duyệt; quản trị giao lại bằng công cụ vượt quyền mức 2 (ADR-0009). `Parent` = đơn vị cha gần nhất có trưởng hoặc phó. `Branch` giữ như cũ. |
| Nguồn "vắng" | Giao diện `IApproverAbsenceProvider` (Platform.Contracts); TIME cài đặt theo đơn nghỉ đã duyệt, nên SYS không phụ thuộc TIME. |
| Lãnh đạo tự trình | Người trình là trưởng hoặc phó của **đơn vị công tác chính** → duyệt luôn: vẫn chạy kiểm tra nghiệp vụ, ghi Audit `Auto_Approve` với lý do "Lãnh đạo đơn vị trình". Văn bản chuyển Đã duyệt ngay. Kiêm nhiệm phó ở đơn vị khác **không** tính. |
| Ngoại lệ | Bước có cờ `requiredForLeaders` ("Bắt buộc cả khi lãnh đạo trình", có trong trình soạn quy trình) vẫn phải duyệt. Dùng kèm `categories`, ví dụ Quyết định (QD) phải lên cấp trên. Bước bắt buộc mà người duyệt là chính người trình thì bỏ qua; bỏ qua hết thì duyệt luôn. |
| Không hồi tố | Người duyệt chốt lúc trình. Trưởng nghỉ phép **sau khi** đã nhận việc → task giữ nguyên, giao lại bằng công cụ vượt quyền. Đổi vai trò chức danh không ảnh hưởng quy trình đang chạy. |

**Hệ quả:**
- Quy tắc cũ "trưởng khoa tự trình thì bỏ cấp khoa, lên thẳng cấp trên" nay chỉ áp cho các bước có cờ `requiredForLeaders`. Test `WorkflowLevelTests` của quy tắc bỏ qua cấp đã đánh dấu các bước là bắt buộc, để vẫn kiểm được quy tắc đó.
- 17 ca kiểm thử trong kế hoạch có test (`LeaderApprovalTests`).
- Seed dev: chức danh Trưởng (GD, TK-NOI, TK-NGOAI, TP-TC), Phó (PGD, PK-NOI); tài khoản `pknoi`. Quy trình văn bản: QD có bước `CAP_2_QD` bắt buộc lên cấp trên.
