NAH management

Mã EMS DIA 07 Phiên bản 1.0 Ngày 03 tháng 11 năm 2026

Trạng thái Phác thảo để rà soát nghiệp vụ và thiết kế

Tài liệu chuyển bộ yêu cầu EMS hiện có thành mô hình lớp, quan hệ dữ liệu, tương tác và hoạt động. Chủ nghiệp vụ dùng các sơ đồ để xác nhận điều kiện xử lý; đội phát triển dùng chúng để thống nhất ranh giới dịch vụ, dữ liệu và các nhánh ngoại lệ trước khi triển khai.

| **Nhóm sơ đồ**      | **Số lượng** | **Phạm vi**                                   |
|---------------------|--------------|-----------------------------------------------|
| Lớp UML             | 13           | Các lớp lõi và 12 nhóm chi tiết               |
| Quan hệ dữ liệu ERD | 22           | Trục tổng thể và toàn bộ 105 thực thể hiện có |
| Tuần tự UML         | 14           | Luồng chung và 13 kịch bản liên phân hệ       |
| Hoạt động UML       | 16           | Luồng tổng thể và 15 quy trình chi tiết       |

## Cách sử dụng

Bắt đầu từ CL00, ERD00, SQ00 và AC00 để xem bốn góc nhìn tổng thể. Dùng bảng phạm vi ở trang sau để tìm sơ đồ của từng phân hệ. Ưu tiên rà soát CL08, ERD18, SQ05, SQ06, AC04 và AC13 cho giấy kiểm định, hiệu chuẩn; CL12, ERD19, ERD20, SQ07, SQ08, AC05 và AC14 cho thông báo email.

Tài liệu Word phục vụ ghi chú và chỉnh sửa thuyết minh. Bản PDF giữ các hình ở dạng vector để phóng to. Gói nguồn có Mermaid, SVG, PNG và các bảng đối chiếu. Tên lớp và trường giữ quy ước Pascal_Snake_Case của bộ tài liệu gốc.

# Cơ sở mô hình và phạm vi áp dụng

Cơ sở đối chiếu là năm tài liệu EMS số 01 đến 05 và sổ yêu cầu dữ liệu số 06 phiên bản 1.0 hiện có. Danh mục nguồn gồm 105 thực thể, 1.302 trường, 154 yêu cầu chức năng, 14 yêu cầu phi chức năng, 34 quy tắc nghiệp vụ và 10 quy trình tổng hợp.

Nền tảng giữ theo thiết kế đã đề xuất: Web React và TypeScript, ứng dụng React Native, API và Worker C# trên ASP.NET Core, SQL Server lưu dữ liệu giao dịch và Outbox, kho tệp riêng lưu bằng chứng có phiên bản. Những tên Service trên sơ đồ là thành phần logic có thể đặt trong một ứng dụng triển khai theo mô đun.

## Mức độ chi tiết

ERD được dựng từ khai báo khóa trong sổ dữ liệu, không phải kết quả đọc cấu trúc một cơ sở dữ liệu đã triển khai. Hình chỉ chọn các trường cần đọc; sổ dữ liệu số 06 vẫn là danh mục đầy đủ. Phương thức trên lớp và Service là đề xuất thiết kế từ các ca sử dụng, chưa phải mã nguồn đã tồn tại.

Mã FR và BR ghi trên mỗi trang thể hiện nhóm yêu cầu liên quan. Quan hệ này hỗ trợ truy vết phạm vi, không có nghĩa một sơ đồ đã mô hình hóa mọi điều kiện kiểm thử của tất cả mã được liệt kê. Các tiêu chí nghiệm thu chi tiết tiếp tục theo SRS và bảng UAT gốc.

## Cách chia phạm vi

Hệ thống có 16 phân hệ nghiệp vụ, phần EQC thuộc quản lý thiết bị, cùng EML và SYS dùng chung. Đào tạo TRN và dự án đề án PRJ được mô hình riêng; chấm công TIME và tiền lương PAY được tách để giữ các phiên bản đầu vào và quyền xem dữ liệu.

Bản phác thảo tập trung vào các luồng ảnh hưởng trạng thái, thời hạn, quyền sử dụng và giao dịch liên phân hệ. Tìm kiếm, danh mục, nhập xuất bảng tính và các màn hình CRUD thông thường được đối chiếu qua yêu cầu nguồn, không tạo một sơ đồ tuần tự riêng cho từng thao tác.

# Ký hiệu và cách đọc sơ đồ

| **Ký hiệu**                   | **Ý nghĩa**                                                                                                               |
|-------------------------------|---------------------------------------------------------------------------------------------------------------------------|
| PK và FK                      | Khóa chính và khóa ngoại đã khai báo trong sổ dữ liệu.                                                                    |
| 1 và 0..1                     | Một bản ghi bắt buộc hoặc tối đa một bản ghi tùy chọn ở đầu quan hệ.                                                      |
| 0..\*                         | Có thể không có hoặc có nhiều bản ghi ở đầu quan hệ.                                                                      |
| R01 R02 và các mã R           | Quan hệ từ khóa ngoại; mã có phạm vi trong từng sơ đồ.                                                                    |
| L01 và các mã L               | Liên kết logic trên sơ đồ lớp; nét đứt, chưa phải khóa ngoại cố định.                                                     |
| Nền tiêu đề xám nhạt trên ERD | Thực thể thuộc phân hệ khác được đưa vào để đọc quan hệ.                                                                  |
| alt else và loop              | Nhánh thay thế, nhánh còn lại và vòng lặp trên sơ đồ tuần tự.                                                             |
| Mũi tên liền và nét đứt       | Trên sơ đồ tuần tự: lời gọi hoặc thông điệp và phản hồi.                                                                  |
| Tròn đen và tròn kép          | Điểm bắt đầu và điểm kết thúc trên sơ đồ hoạt động.                                                                       |
| Hình thoi và thanh đen        | Hình thoi có chữ là quyết định, hình thoi nhỏ rỗng là gộp luồng thay thế; thanh đen tách hoặc đồng bộ các việc song song. |

## Quy tắc quan hệ dữ liệu

Một FK bắt buộc suy ra mỗi bản ghi con có 1 cha; FK tùy chọn suy ra 0..1 cha. Khi chưa có ràng buộc duy nhất theo FK, phía cha có 0..\* con. Điều kiện như một tài khoản đang hoạt động hoặc một phân công chính tại một thời điểm là quy tắc theo thời gian, không tự suy ra quan hệ SQL một một cho toàn bộ lịch sử.

Company_ID và các trường người tạo, người cập nhật, thời điểm và Row_Version được lược trên phần lớn hình. Quan_he_khoa_ngoai.csv giữ đủ 465 FK, gồm 163 FK nghiệp vụ, 104 FK công ty và 198 FK phục vụ dấu vết. Quan_he_tren_so_do.csv giải thích chính xác từng mã R và L.

Liên kết Resource_Type và Resource_ID, Source_Type và Source_ID là tham chiếu đa loại. Không vẽ chúng thành FK cố định tới Document hoặc Email_Message. Trong nguồn Mermaid, ERD dùng đường non identifying với cùng bội số; đường nét đứt đó không biểu thị một FK bị thiếu.

# Tra cứu theo phân hệ

Bảng chỉ ra sơ đồ chủ đạo của từng phân hệ. Những sơ đồ này có thể dùng thêm thực thể hoặc tác nhân ngoài phân hệ để diễn tả một giao dịch đầy đủ. Các mã phân hệ và tên đầy đủ giữ theo danh mục nguồn.

| **Phân hệ** | **Lớp**   | **Quan hệ** | **Tuần tự**    | **Hoạt động** |
|-------------|-----------|-------------|----------------|---------------|
| ORG         | CL01      | ERD01       | SQ01 SQ02      | AC11          |
| IAM         | CL01      | ERD02       | SQ00 SQ02 SQ11 | AC12          |
| HR          | CL02      | ERD03       | SQ01 SQ02      | AC01          |
| TIME        | CL03      | ERD04       | SQ03           | AC02          |
| PAY         | CL03      | ERD05       | SQ03           | AC02          |
| FIN         | CL04      | ERD06       | SQ03 SQ04      | AC02 AC03     |
| AST         | CL07 CL08 | ERD07 ERD18 | SQ05 SQ06      | AC04 AC13     |
| INV         | CL06      | ERD08       | SQ04 SQ12      | AC03 AC09     |
| PUR         | CL05      | ERD09 ERD10 | SQ04           | AC03          |
| DOC         | CL09      | ERD11       | SQ11           | AC08          |
| CER         | CL02      | ERD12       | SQ09           | AC06          |
| TRN         | CL02      | ERD13       | SQ09           | AC06          |
| PRJ         | CL10      | ERD14       | SQ13           | AC10          |
| RSK         | CL10      | ERD15       | SQ10 SQ13      | AC15          |
| CRM         | CL11      | ERD16       | SQ07 SQ10      | AC05 AC07     |
| CASE        | CL11      | ERD17       | SQ10           | AC07          |
| EQC         | CL08      | ERD18       | SQ05 SQ06      | AC04 AC13     |
| EML         | CL12      | ERD19 ERD20 | SQ07 SQ08      | AC05 AC14     |
| SYS         | CL09 CL12 | ERD21       | SQ00 SQ08 SQ11 | AC00 AC12     |

Đọc CL00 và ERD00 để định vị các lớp lõi. Hai hình tổng thể này cố ý chọn trục dữ liệu chính; các hình ERD01 đến ERD21 mới là tập bao phủ đầy đủ thực thể. SQ00 và AC00 trình bày cách một thao tác đi qua xác thực, quy trình, giao dịch và xử lý nền.

# Các quyết định cần chốt trước khi lập trình

## Phạm vi giấy tờ thiết bị

D07 cần xác nhận cách ưu tiên yêu cầu theo loại thiết bị, thiết bị cá thể, phạm vi đo hoặc sử dụng và ngoại lệ được phê duyệt. Equipment_Requirement hiện cho phép tham chiếu loại hoặc cá thể tùy chọn; thiết kế vật lý cần chốt điều kiện hợp lệ của hai trường này. Thiếu cấu hình phải trả Undetermined và chặn giao dịch, không tự coi là được miễn giấy.

## Thời điểm hết hạn

D16 cần xác nhận quy ước ngày và giờ. Đề xuất với giấy chỉ ghi ngày là hiệu lực đến hết ngày địa phương Asia/Ho_Chi_Minh, chuẩn hóa khoảng đầu bao gồm cuối loại trừ. Giấy không thời hạn phải có No_Expiry rõ ràng. Khi đánh giá, hợp các khoảng hiệu lực phải phủ toàn bộ khoảng sử dụng; giấy kỳ sau không xóa khoảng trống giữa hai kỳ.

## Các chi tiết dữ liệu còn phải thiết kế

Quan hệ Risk và Incident cần bảng nối nhiều nhiều theo yêu cầu nghiệp vụ; 105 thực thể hiện có chưa chứa bảng đó. Project_Task.Parent_Task_ID chỉ là cây công việc; phụ thuộc trước sau cần quan hệ riêng. Stock_Count mới ở mức đầu đợt; cần dòng kiểm kê và căn cứ điều chỉnh. Đây là phần đề nghị bổ sung, chưa được đưa vào ERD như các bảng đã chốt.

## Ràng buộc triển khai và kiểm soát

Chốt các khóa duy nhất theo phạm vi, lịch sử ngày hiệu lực, ràng buộc cùng Company_ID và xử lý đồng thời tại SQL Server. Chốt chính sách lưu bằng chứng, ủy quyền phê duyệt, SLA, lỗi khi dịch vụ email không trả kết quả và giao diện tích hợp. Các điểm này phải được duyệt cùng chủ nghiệp vụ trước khi khóa thiết kế vật lý.

# Điều kiện thiết bị và trạng thái email

## Thiết bị được phép sử dụng

Kết quả Eligible yêu cầu trạng thái kỹ thuật và vòng đời cho phép, cấu hình yêu cầu đầy đủ, giấy đúng thiết bị và phạm vi, đã xác minh và được chấp nhận, cùng hiệu lực phủ trọn khoảng sử dụng. Hai kết quả Not_Eligible và Undetermined đều chặn thao tác. Kiểm tra ở lúc đặt lịch và lặp lại lúc bắt đầu sử dụng, đọc dữ liệu thu hồi và trạng thái mới nhất.

Đang gia hạn không kéo dài giấy cũ. Tác vụ nhắc hạn chỉ hỗ trợ chuẩn bị, không phải nguồn quyết định quyền sử dụng. Chặn giao dịch trong EMS không tự khóa hoạt động vật lý của máy; việc nối tới bộ điều khiển thiết bị phải có phạm vi tích hợp riêng.

## Email theo mẫu hoặc tự soạn

Người soạn chọn mẫu có phiên bản hoặc nhập nội dung, chọn người nhận và tệp trong quyền, rồi xem trước từng thư. Bản được duyệt chốt nội dung, danh sách và tệp. Thay đổi những thành phần này phải duyệt lại. Tệp cá nhân được ghép đúng từng người, không dùng chung một danh sách tệp nhạy cảm cho cả đợt.

Trạng thái nghiệp vụ và Outbox được ghi cùng giao dịch SQL. Worker nhận việc có lease, theo dõi từng lần gửi và giới hạn thử lại. Accepted_By_Provider chỉ là dịch vụ đã tiếp nhận; Delivered, Bounced hoặc xác nhận đọc chỉ ghi khi có căn cứ tương ứng. Mất phản hồi sau gửi là Unknown và cần đối soát trước khi phát lại.

## Ranh giới giao dịch

Mỗi lời gọi liên mô đun trên sơ đồ là tương tác logic. Quyết định dùng giao dịch chung, sự kiện nội bộ hay tích hợp ngoài phụ thuộc ranh giới triển khai. Không giả định một giao dịch SQL có thể bao phủ dịch vụ email, ngân hàng hoặc hệ thống ngoài; phải giữ mã đối soát và đường xử lý lỗi tương ứng.

# Danh mục sơ đồ lớp

Các lớp mang dữ liệu nghiệp vụ giữ tên từ mô hình nguồn. Các phương thức chỉ thể hiện hành vi chính được đề xuất; lớp có nhãn service liệt kê điểm điều phối của nhóm, không hàm ý phải triển khai thành một dịch vụ mạng riêng.

| **Mã** | **Tên sơ đồ**                         | **Trang** |
|--------|---------------------------------------|-----------|
| CL00   | Các lớp lõi và liên kết xuyên phân hệ | 11        |
| CL01   | Tổ chức tài khoản và phân quyền       | 12        |
| CL02   | Nhân sự năng lực và đào tạo           | 13        |
| CL03   | Chấm công và tính lương               | 14        |
| CL04   | Ngân sách thanh toán và công nợ       | 15        |
| CL05   | Mua sắm và nhận hàng                  | 16        |
| CL06   | Vật tư tồn kho và giữ chỗ             | 17        |
| CL07   | Vòng đời tài sản và thiết bị          | 18        |
| CL08   | Đánh giá điều kiện sử dụng thiết bị   | 19        |
| CL09   | Tài liệu và quy trình phê duyệt       | 20        |
| CL10   | Dự án rủi ro và khắc phục             | 21        |
| CL11   | Khách hàng và hồ sơ khiếu nại         | 22        |
| CL12   | Mẫu email thư cá nhân và xử lý nền    | 23        |

Mỗi mã tương ứng một trang hình trong phần tiếp theo và một tệp .mmd, .svg, .png cùng tên. Danh_muc_so_do.csv lưu danh sách FR và BR liên quan đầy đủ; Diagram_Model.json giữ cấu trúc có thể xử lý bằng chương trình.

# Danh mục sơ đồ quan hệ dữ liệu

Các hình chia theo nhóm để đọc được quan hệ. Thực thể ngoài nhóm có nền xám nhạt. Một số FK ra ngoài phạm vi hình vẫn xuất hiện ở thuộc tính, còn đường nối đầy đủ tra tại bảng quan hệ đi kèm.

| **Mã** | **Tên sơ đồ**                              | **Trang** |
|--------|--------------------------------------------|-----------|
| ERD00  | Trục dữ liệu tổ chức con người và thiết bị | 24        |
| ERD01  | Cơ cấu tổ chức                             | 25        |
| ERD02  | Người dùng và quyền                        | 26        |
| ERD03  | Hồ sơ nhân sự                              | 27        |
| ERD04  | Ca công và nghỉ phép                       | 28        |
| ERD05  | Kỳ lương và điều chỉnh                     | 29        |
| ERD06  | Ngân sách thu chi và công nợ               | 30        |
| ERD07  | Thiết bị bàn giao và bảo trì               | 31        |
| ERD08  | Vật tư kho và số dư                        | 32        |
| ERD09  | Nhu cầu báo giá và đơn mua                 | 33        |
| ERD10  | Nhận hàng nghiệm thu và hóa đơn            | 34        |
| ERD11  | Tài liệu và bằng chứng                     | 35        |
| ERD12  | Bằng cấp và yêu cầu vị trí                 | 36        |
| ERD13  | Đào tạo và kết quả                         | 37        |
| ERD14  | Dự án công việc và thời gian               | 38        |
| ERD15  | Rủi ro sự cố và hành động                  | 39        |
| ERD16  | Khách hàng và tương tác                    | 40        |
| ERD17  | Yêu cầu khiếu nại và SLA                   | 41        |
| ERD18  | Kiểm định hiệu chuẩn và hiệu lực           | 42        |
| ERD19  | Mẫu đợt gửi và thư thực tế                 | 43        |
| ERD20  | Outbox thông báo và lần gửi                | 44        |
| ERD21  | Phê duyệt nhật ký và tích hợp              | 45        |

Mỗi mã tương ứng một trang hình trong phần tiếp theo và một tệp .mmd, .svg, .png cùng tên. Danh_muc_so_do.csv lưu danh sách FR và BR liên quan đầy đủ; Diagram_Model.json giữ cấu trúc có thể xử lý bằng chương trình.

# Danh mục sơ đồ tuần tự

Đọc thông điệp từ trên xuống. Một số tác nhân gom nhiều vai trò để giữ tối đa năm cột; phân quyền thực hiện theo SRS, không suy ra mọi vai trò có cùng quyền vì xuất hiện ở cùng cột.

| **Mã** | **Tên sơ đồ**                                | **Trang** |
|--------|----------------------------------------------|-----------|
| SQ00   | Một thao tác nghiệp vụ từ Web hoặc App       | 46        |
| SQ01   | Tiếp nhận nhân viên và giao nguồn lực        | 47        |
| SQ02   | Nghỉ việc thu hồi quyền và lưu lịch sử       | 48        |
| SQ03   | Chốt công tính lương và chi trả              | 49        |
| SQ04   | Mua sắm nhận từng phần và đối chiếu chi      | 50        |
| SQ05   | Tiếp nhận xác minh giấy kiểm định hiệu chuẩn | 51        |
| SQ06   | Kiểm tra thiết bị khi đặt lịch và bắt đầu    | 52        |
| SQ07   | Soạn xem trước và duyệt email                | 53        |
| SQ08   | Worker gửi email và xử lý kết quả chưa rõ    | 54        |
| SQ09   | Đào tạo và ghi nhận chứng chỉ hợp lệ         | 55        |
| SQ10   | Khiếu nại và hành động khắc phục             | 56        |
| SQ11   | Phát hành và tải văn bản đúng quyền          | 57        |
| SQ12   | Kiểm kê và điều chỉnh số dư kho              | 58        |
| SQ13   | Dự án thay đổi phạm vi và nghiệm thu         | 59        |

Mỗi mã tương ứng một trang hình trong phần tiếp theo và một tệp .mmd, .svg, .png cùng tên. Danh_muc_so_do.csv lưu danh sách FR và BR liên quan đầy đủ; Diagram_Model.json giữ cấu trúc có thể xử lý bằng chương trình.

# Danh mục sơ đồ hoạt động

Hình thoi luôn có nhánh điều kiện. Chỉ thanh fork và join biểu diễn song song; các cột trái giữa phải phục vụ bố cục, không phải làn trách nhiệm. Phê duyệt chi tiết và ma trận người duyệt tiếp tục theo quy trình nguồn.

| **Mã** | **Tên sơ đồ**                              | **Trang** |
|--------|--------------------------------------------|-----------|
| AC00   | Hoạt động tổng thể và các nhóm nghiệp vụ   | 60        |
| AC01   | Tiếp nhận và nghỉ việc                     | 61        |
| AC02   | Từ lượt công tới lương và chi trả          | 62        |
| AC03   | Nhu cầu mua nhận hàng và thanh toán        | 63        |
| AC04   | Thực hiện lại kiểm định hoặc hiệu chuẩn    | 64        |
| AC05   | Soạn và phát hành thông báo email          | 65        |
| AC06   | Đào tạo và đáp ứng yêu cầu năng lực        | 66        |
| AC07   | Khiếu nại sự cố và hành động khắc phục     | 67        |
| AC08   | Phát hành văn bản và xác nhận đã đọc       | 68        |
| AC09   | Kiểm kê và điều chỉnh kho                  | 69        |
| AC10   | Dự án đề án và nghiệm thu                  | 70        |
| AC11   | Thay đổi cơ cấu có ngày hiệu lực           | 71        |
| AC12   | Kiểm tra quyền tại API và tải dữ liệu      | 72        |
| AC13   | Đánh giá hiệu lực giấy tờ và quyền sử dụng | 73        |
| AC14   | Xử lý hàng đợi email và đối soát           | 74        |
| AC15   | Rủi ro và kiểm tra hiệu quả khắc phục      | 75        |

Mỗi mã tương ứng một trang hình trong phần tiếp theo và một tệp .mmd, .svg, .png cùng tên. Danh_muc_so_do.csv lưu danh sách FR và BR liên quan đầy đủ; Diagram_Model.json giữ cấu trúc có thể xử lý bằng chương trình.

# CL00 Các lớp lõi và liên kết xuyên phân hệ

Sơ đồ lớp Phân hệ ORG, HR, IAM, AST, CRM, CASE, PRJ, DOC

*(Hình CL00: xem nguồn Mermaid [../diagrams/mermaid/CL00.mmd](../diagrams/mermaid/CL00.mmd))*

Lược đồ khái niệm chỉ chọn lớp lõi. Quan hệ Employee với Department được thực hiện qua Employee_Assignment; các lớp con xem ở sơ đồ chi tiết.

Yêu cầu liên quan FR-ORG-001 đến 008; FR-IAM-001 đến 008; FR-HR-001 đến 008; FR-AST-001 đến 008; FR-DOC-001 đến 008; FR-PRJ-001 đến 008; FR-CRM-001 đến 008; FR-CASE-001 đến 008  
Quy tắc BR-ORG-01; BR-HR-01; BR-IAM-01 đến 02; BR-WF-02; BR-TIME-02; BR-INV-02; BR-DOC-01; BR-CASE-01; BR-DATA-01

# CL01 Tổ chức tài khoản và phân quyền

Sơ đồ lớp Phân hệ ORG, IAM

*(Hình CL01: xem nguồn Mermaid [../diagrams/mermaid/CL01.mmd](../diagrams/mermaid/CL01.mmd))*

Quyền hành động được kết hợp phạm vi công ty hồ sơ và trường. Một nhân viên có tối đa một tài khoản đang hoạt động là ràng buộc nghiệp vụ theo thời gian.

Yêu cầu liên quan FR-ORG-001 đến 008; FR-IAM-001 đến 008  
Quy tắc BR-ORG-01; BR-HR-01; BR-IAM-01 đến 02; BR-DATA-01

# CL02 Nhân sự năng lực và đào tạo

Sơ đồ lớp Phân hệ HR, CER, TRN

*(Hình CL02: xem nguồn Mermaid [../diagrams/mermaid/CL02.mmd](../diagrams/mermaid/CL02.mmd))*

Tham gia, hoàn thành, đạt kết quả và có chứng chỉ hợp lệ là các kết quả khác nhau.

Yêu cầu liên quan FR-HR-001 đến 008; FR-CER-001 đến 006; FR-TRN-001 đến 006  
Quy tắc BR-HR-01; BR-CER-01

# CL03 Chấm công và tính lương

Sơ đồ lớp Phân hệ TIME, PAY

*(Hình CL03: xem nguồn Mermaid [../diagrams/mermaid/CL03.mmd](../diagrams/mermaid/CL03.mmd))*

Kỳ lương giữ phiên bản công và công thức. Kỳ đã khóa được điều chỉnh bằng hồ sơ riêng.

Yêu cầu liên quan FR-TIME-001 đến 008; FR-PAY-001 đến 008  
Quy tắc BR-WF-02; BR-TIME-01 đến 02; BR-PAY-01; BR-INT-01

# CL04 Ngân sách thanh toán và công nợ

Sơ đồ lớp Phân hệ FIN

*(Hình CL04: xem nguồn Mermaid [../diagrams/mermaid/CL04.mmd](../diagrams/mermaid/CL04.mmd))*

Service điều phối giao dịch giữ ngân sách, chi trả và đối soát. Các thao tác service là đề xuất thiết kế từ SRS.

Yêu cầu liên quan FR-FIN-001 đến 008  
Quy tắc BR-WF-02; BR-FIN-01 đến 02; BR-INT-01

# CL05 Mua sắm và nhận hàng

Sơ đồ lớp Phân hệ PUR

*(Hình CL05: xem nguồn Mermaid [../diagrams/mermaid/CL05.mmd](../diagrams/mermaid/CL05.mmd))*

Đối chiếu thanh toán dựa trên đơn mua, nhận hàng hoặc nghiệm thu và hóa đơn; tạm ứng là luồng riêng.

Yêu cầu liên quan FR-PUR-001 đến 008  
Quy tắc BR-PUR-01

# CL06 Vật tư tồn kho và giữ chỗ

Sơ đồ lớp Phân hệ INV

*(Hình CL06: xem nguồn Mermaid [../diagrams/mermaid/CL06.mmd](../diagrams/mermaid/CL06.mmd))*

Ghi chứng từ và cập nhật số dư trong cùng giao dịch. Chặn cấp vật tư hết hạn hoặc bị cách ly.

Yêu cầu liên quan FR-INV-001 đến 008  
Quy tắc BR-INV-01 đến 02

# CL07 Vòng đời tài sản và thiết bị

Sơ đồ lớp Phân hệ AST

*(Hình CL07: xem nguồn Mermaid [../diagrams/mermaid/CL07.mmd](../diagrams/mermaid/CL07.mmd))*

Bàn giao, kỹ thuật, bảo trì và điều kiện hồ sơ là các khía cạnh riêng. Chặn giao dịch EMS không tự khóa máy vật lý.

Yêu cầu liên quan FR-AST-001 đến 008  
Quy tắc BR-INV-02

# CL08 Đánh giá điều kiện sử dụng thiết bị

Sơ đồ lớp Phân hệ AST, EQC, DOC

*(Hình CL08: xem nguồn Mermaid [../diagrams/mermaid/CL08.mmd](../diagrams/mermaid/CL08.mmd))*

Service kiểm tra bộ yêu cầu, phạm vi và hợp các khoảng hiệu lực. Chỉ Eligible cho phép giao dịch; đang gia hạn không kéo dài giấy cũ.

Yêu cầu liên quan FR-AST-001 đến 008; FR-DOC-001 đến 008; FR-EQC-001 đến 012  
Quy tắc BR-WF-02; BR-INV-02; BR-DOC-01; BR-EQC-01 đến 07

# CL09 Tài liệu và quy trình phê duyệt

Sơ đồ lớp Phân hệ DOC, SYS

*(Hình CL09: xem nguồn Mermaid [../diagrams/mermaid/CL09.mmd](../diagrams/mermaid/CL09.mmd))*

Workflow_Instance.Resource_ID và Document_Link.Source_ID là liên kết đa loại; không phải khóa ngoại cố định tới Document.

Yêu cầu liên quan FR-DOC-001 đến 008; FR-SYS-001 đến 008  
Quy tắc BR-WF-01 đến 02; BR-DOC-01; BR-DATA-03

# CL10 Dự án rủi ro và khắc phục

Sơ đồ lớp Phân hệ PRJ, RSK

*(Hình CL10: xem nguồn Mermaid [../diagrams/mermaid/CL10.mmd](../diagrams/mermaid/CL10.mmd))*

Liên kết Risk với Incident theo nhiều nhiều là yêu cầu logic; danh mục hiện có chưa có bảng nối trực tiếp.

Yêu cầu liên quan FR-PRJ-001 đến 008; FR-RSK-001 đến 006  
Quy tắc BR-TIME-02; BR-RSK-01

# CL11 Khách hàng và hồ sơ khiếu nại

Sơ đồ lớp Phân hệ CRM, CASE

*(Hình CL11: xem nguồn Mermaid [../diagrams/mermaid/CL11.mmd](../diagrams/mermaid/CL11.mmd))*

Giá trị cơ hội không đồng nghĩa doanh thu. SLA có lịch và điều kiện tạm dừng; ghi chú nội bộ tách quyền.

Yêu cầu liên quan FR-CRM-001 đến 008; FR-CASE-001 đến 008  
Quy tắc BR-CASE-01

# CL12 Mẫu email thư cá nhân và xử lý nền

Sơ đồ lớp Phân hệ EML

*(Hình CL12: xem nguồn Mermaid [../diagrams/mermaid/CL12.mmd](../diagrams/mermaid/CL12.mmd))*

Nội dung và người nhận được chốt khi duyệt. Outbox liên kết nguồn theo loại và mã; lỗi kết quả chưa rõ cần đối soát.

Yêu cầu liên quan FR-EML-001 đến 012  
Quy tắc BR-EML-01 đến 05

# ERD00 Trục dữ liệu tổ chức con người và thiết bị

Sơ đồ quan hệ dữ liệu Phân hệ ORG, HR, IAM, AST, CASE

*(Hình ERD00: xem nguồn Mermaid [../diagrams/mermaid/ERD00.mmd](../diagrams/mermaid/ERD00.mmd))*

Chỉ thể hiện trục quan hệ lõi. Bộ ERD chi tiết bao phủ toàn bộ 105 thực thể trong sổ dữ liệu; khóa công ty và người tạo cập nhật được giải thích dùng chung.

Yêu cầu liên quan FR-ORG-001 đến 008; FR-IAM-001 đến 008; FR-HR-001 đến 008; FR-AST-001 đến 008; FR-CASE-001 đến 008  
Quy tắc BR-ORG-01; BR-HR-01; BR-IAM-01 đến 02; BR-INV-02; BR-CASE-01; BR-DATA-01

# ERD01 Cơ cấu tổ chức

Sơ đồ quan hệ dữ liệu Phân hệ ORG

*(Hình ERD01: xem nguồn Mermaid [../diagrams/mermaid/ERD01.mmd](../diagrams/mermaid/ERD01.mmd))*

Đường liền biểu diễn khóa ngoại có trong sổ dữ liệu. Chỉ hiển thị các trường chính để đọc sơ đồ; danh mục quan hệ đi kèm giữ đầy đủ các khóa.

Yêu cầu liên quan FR-ORG-001 đến 008  
Quy tắc BR-ORG-01; BR-HR-01

# ERD02 Người dùng và quyền

Sơ đồ quan hệ dữ liệu Phân hệ IAM

*(Hình ERD02: xem nguồn Mermaid [../diagrams/mermaid/ERD02.mmd](../diagrams/mermaid/ERD02.mmd))*

Đường liền biểu diễn khóa ngoại có trong sổ dữ liệu. Chỉ hiển thị các trường chính để đọc sơ đồ; danh mục quan hệ đi kèm giữ đầy đủ các khóa.

Yêu cầu liên quan FR-IAM-001 đến 008  
Quy tắc BR-IAM-01 đến 02; BR-DATA-01

# ERD03 Hồ sơ nhân sự

Sơ đồ quan hệ dữ liệu Phân hệ HR

*(Hình ERD03: xem nguồn Mermaid [../diagrams/mermaid/ERD03.mmd](../diagrams/mermaid/ERD03.mmd))*

Đường liền biểu diễn khóa ngoại có trong sổ dữ liệu. Chỉ hiển thị các trường chính để đọc sơ đồ; danh mục quan hệ đi kèm giữ đầy đủ các khóa.

Yêu cầu liên quan FR-HR-001 đến 008  
Quy tắc BR-HR-01

# ERD04 Ca công và nghỉ phép

Sơ đồ quan hệ dữ liệu Phân hệ TIME

*(Hình ERD04: xem nguồn Mermaid [../diagrams/mermaid/ERD04.mmd](../diagrams/mermaid/ERD04.mmd))*

Đường liền biểu diễn khóa ngoại có trong sổ dữ liệu. Chỉ hiển thị các trường chính để đọc sơ đồ; danh mục quan hệ đi kèm giữ đầy đủ các khóa.

Yêu cầu liên quan FR-TIME-001 đến 008  
Quy tắc BR-TIME-01 đến 02; BR-PAY-01; BR-INT-01

# ERD05 Kỳ lương và điều chỉnh

Sơ đồ quan hệ dữ liệu Phân hệ PAY

*(Hình ERD05: xem nguồn Mermaid [../diagrams/mermaid/ERD05.mmd](../diagrams/mermaid/ERD05.mmd))*

Đường liền biểu diễn khóa ngoại có trong sổ dữ liệu. Chỉ hiển thị các trường chính để đọc sơ đồ; danh mục quan hệ đi kèm giữ đầy đủ các khóa.

Yêu cầu liên quan FR-PAY-001 đến 008  
Quy tắc BR-WF-02; BR-PAY-01

# ERD06 Ngân sách thu chi và công nợ

Sơ đồ quan hệ dữ liệu Phân hệ FIN

*(Hình ERD06: xem nguồn Mermaid [../diagrams/mermaid/ERD06.mmd](../diagrams/mermaid/ERD06.mmd))*

Đường liền biểu diễn khóa ngoại có trong sổ dữ liệu. Chỉ hiển thị các trường chính để đọc sơ đồ; danh mục quan hệ đi kèm giữ đầy đủ các khóa.

Yêu cầu liên quan FR-FIN-001 đến 008  
Quy tắc BR-WF-02; BR-FIN-01 đến 02; BR-INT-01

# ERD07 Thiết bị bàn giao và bảo trì

Sơ đồ quan hệ dữ liệu Phân hệ AST

*(Hình ERD07: xem nguồn Mermaid [../diagrams/mermaid/ERD07.mmd](../diagrams/mermaid/ERD07.mmd))*

Đường liền biểu diễn khóa ngoại có trong sổ dữ liệu. Chỉ hiển thị các trường chính để đọc sơ đồ; danh mục quan hệ đi kèm giữ đầy đủ các khóa.

Yêu cầu liên quan FR-AST-001 đến 008  
Quy tắc BR-INV-02

# ERD08 Vật tư kho và số dư

Sơ đồ quan hệ dữ liệu Phân hệ INV

*(Hình ERD08: xem nguồn Mermaid [../diagrams/mermaid/ERD08.mmd](../diagrams/mermaid/ERD08.mmd))*

Đường liền biểu diễn khóa ngoại có trong sổ dữ liệu. Chỉ hiển thị các trường chính để đọc sơ đồ; danh mục quan hệ đi kèm giữ đầy đủ các khóa.

Yêu cầu liên quan FR-INV-001 đến 008  
Quy tắc BR-INV-01 đến 02

# ERD09 Nhu cầu báo giá và đơn mua

Sơ đồ quan hệ dữ liệu Phân hệ PUR

*(Hình ERD09: xem nguồn Mermaid [../diagrams/mermaid/ERD09.mmd](../diagrams/mermaid/ERD09.mmd))*

Đường liền biểu diễn khóa ngoại có trong sổ dữ liệu. Chỉ hiển thị các trường chính để đọc sơ đồ; danh mục quan hệ đi kèm giữ đầy đủ các khóa.

Yêu cầu liên quan FR-PUR-001 đến 008  
Quy tắc BR-PUR-01

# ERD10 Nhận hàng nghiệm thu và hóa đơn

Sơ đồ quan hệ dữ liệu Phân hệ PUR

*(Hình ERD10: xem nguồn Mermaid [../diagrams/mermaid/ERD10.mmd](../diagrams/mermaid/ERD10.mmd))*

Đường liền biểu diễn khóa ngoại có trong sổ dữ liệu. Chỉ hiển thị các trường chính để đọc sơ đồ; danh mục quan hệ đi kèm giữ đầy đủ các khóa.

Yêu cầu liên quan FR-PUR-001 đến 008  
Quy tắc BR-PUR-01

# ERD11 Tài liệu và bằng chứng

Sơ đồ quan hệ dữ liệu Phân hệ DOC

*(Hình ERD11: xem nguồn Mermaid [../diagrams/mermaid/ERD11.mmd](../diagrams/mermaid/ERD11.mmd))*

Đường liền biểu diễn khóa ngoại có trong sổ dữ liệu. Chỉ hiển thị các trường chính để đọc sơ đồ; danh mục quan hệ đi kèm giữ đầy đủ các khóa.

Yêu cầu liên quan FR-DOC-001 đến 008  
Quy tắc BR-WF-02; BR-DOC-01

# ERD12 Bằng cấp và yêu cầu vị trí

Sơ đồ quan hệ dữ liệu Phân hệ CER

*(Hình ERD12: xem nguồn Mermaid [../diagrams/mermaid/ERD12.mmd](../diagrams/mermaid/ERD12.mmd))*

Đường liền biểu diễn khóa ngoại có trong sổ dữ liệu. Chỉ hiển thị các trường chính để đọc sơ đồ; danh mục quan hệ đi kèm giữ đầy đủ các khóa.

Yêu cầu liên quan FR-CER-001 đến 006  
Quy tắc BR-CER-01

# ERD13 Đào tạo và kết quả

Sơ đồ quan hệ dữ liệu Phân hệ TRN

*(Hình ERD13: xem nguồn Mermaid [../diagrams/mermaid/ERD13.mmd](../diagrams/mermaid/ERD13.mmd))*

Đường liền biểu diễn khóa ngoại có trong sổ dữ liệu. Chỉ hiển thị các trường chính để đọc sơ đồ; danh mục quan hệ đi kèm giữ đầy đủ các khóa.

Yêu cầu liên quan FR-TRN-001 đến 006  
Quy tắc BR-CER-01

# ERD14 Dự án công việc và thời gian

Sơ đồ quan hệ dữ liệu Phân hệ PRJ

*(Hình ERD14: xem nguồn Mermaid [../diagrams/mermaid/ERD14.mmd](../diagrams/mermaid/ERD14.mmd))*

Đường liền biểu diễn khóa ngoại có trong sổ dữ liệu. Chỉ hiển thị các trường chính để đọc sơ đồ; danh mục quan hệ đi kèm giữ đầy đủ các khóa.

Yêu cầu liên quan FR-PRJ-001 đến 008  
Quy tắc BR-TIME-02

# ERD15 Rủi ro sự cố và hành động

Sơ đồ quan hệ dữ liệu Phân hệ RSK

*(Hình ERD15: xem nguồn Mermaid [../diagrams/mermaid/ERD15.mmd](../diagrams/mermaid/ERD15.mmd))*

Đường liền biểu diễn khóa ngoại có trong sổ dữ liệu. Chỉ hiển thị các trường chính để đọc sơ đồ; danh mục quan hệ đi kèm giữ đầy đủ các khóa. Quan hệ nhiều nhiều Risk và Incident chưa có bảng nối trong danh mục hiện tại.

Yêu cầu liên quan FR-RSK-001 đến 006  
Quy tắc BR-RSK-01

# ERD16 Khách hàng và tương tác

Sơ đồ quan hệ dữ liệu Phân hệ CRM

*(Hình ERD16: xem nguồn Mermaid [../diagrams/mermaid/ERD16.mmd](../diagrams/mermaid/ERD16.mmd))*

Đường liền biểu diễn khóa ngoại có trong sổ dữ liệu. Chỉ hiển thị các trường chính để đọc sơ đồ; danh mục quan hệ đi kèm giữ đầy đủ các khóa.

Yêu cầu liên quan FR-CRM-001 đến 008

# ERD17 Yêu cầu khiếu nại và SLA

Sơ đồ quan hệ dữ liệu Phân hệ CASE

*(Hình ERD17: xem nguồn Mermaid [../diagrams/mermaid/ERD17.mmd](../diagrams/mermaid/ERD17.mmd))*

Đường liền biểu diễn khóa ngoại có trong sổ dữ liệu. Chỉ hiển thị các trường chính để đọc sơ đồ; danh mục quan hệ đi kèm giữ đầy đủ các khóa.

Yêu cầu liên quan FR-CASE-001 đến 008  
Quy tắc BR-CASE-01

# ERD18 Kiểm định hiệu chuẩn và hiệu lực

Sơ đồ quan hệ dữ liệu Phân hệ EQC

*(Hình ERD18: xem nguồn Mermaid [../diagrams/mermaid/ERD18.mmd](../diagrams/mermaid/ERD18.mmd))*

Đường liền biểu diễn khóa ngoại có trong sổ dữ liệu. Chỉ hiển thị các trường chính để đọc sơ đồ; danh mục quan hệ đi kèm giữ đầy đủ các khóa. Bộ yêu cầu áp dụng cần chốt theo D07; quy tắc ngày hết hạn cần chốt theo D16.

Yêu cầu liên quan FR-EQC-001 đến 012  
Quy tắc BR-EQC-01 đến 07

# ERD19 Mẫu đợt gửi và thư thực tế

Sơ đồ quan hệ dữ liệu Phân hệ EML

*(Hình ERD19: xem nguồn Mermaid [../diagrams/mermaid/ERD19.mmd](../diagrams/mermaid/ERD19.mmd))*

Đường liền biểu diễn khóa ngoại có trong sổ dữ liệu. Chỉ hiển thị các trường chính để đọc sơ đồ; danh mục quan hệ đi kèm giữ đầy đủ các khóa.

Yêu cầu liên quan FR-EML-001 đến 012  
Quy tắc BR-EML-01 đến 05

# ERD20 Outbox thông báo và lần gửi

Sơ đồ quan hệ dữ liệu Phân hệ EML

*(Hình ERD20: xem nguồn Mermaid [../diagrams/mermaid/ERD20.mmd](../diagrams/mermaid/ERD20.mmd))*

Đường liền biểu diễn khóa ngoại có trong sổ dữ liệu. Chỉ hiển thị các trường chính để đọc sơ đồ; danh mục quan hệ đi kèm giữ đầy đủ các khóa. Outbox_Event.Source_ID là liên kết đa loại, nên không vẽ thành khóa ngoại tới Email_Message.

Yêu cầu liên quan FR-EML-001 đến 012  
Quy tắc BR-EML-01 đến 05

# ERD21 Phê duyệt nhật ký và tích hợp

Sơ đồ quan hệ dữ liệu Phân hệ SYS

*(Hình ERD21: xem nguồn Mermaid [../diagrams/mermaid/ERD21.mmd](../diagrams/mermaid/ERD21.mmd))*

Đường liền biểu diễn khóa ngoại có trong sổ dữ liệu. Chỉ hiển thị các trường chính để đọc sơ đồ; danh mục quan hệ đi kèm giữ đầy đủ các khóa.

Yêu cầu liên quan FR-SYS-001 đến 008  
Quy tắc BR-WF-01; BR-DATA-03

# SQ00 Một thao tác nghiệp vụ từ Web hoặc App

Sơ đồ tuần tự Phân hệ IAM, SYS

*(Hình SQ00: xem nguồn Mermaid [../diagrams/mermaid/SQ00.mmd](../diagrams/mermaid/SQ00.mmd))*

API kiểm tra quyền dù người gọi bỏ qua giao diện. 202 chỉ xác nhận tiếp nhận công việc nền.

Yêu cầu liên quan FR-IAM-001 đến 008; FR-SYS-001 đến 008  
Quy tắc BR-IAM-01 đến 02; BR-WF-01; BR-DATA-01; BR-DATA-03

# SQ01 Tiếp nhận nhân viên và giao nguồn lực

Sơ đồ tuần tự Phân hệ ORG, HR, IAM, AST, TRN, SYS WF01

*(Hình SQ01: xem nguồn Mermaid [../diagrams/mermaid/SQ01.mmd](../diagrams/mermaid/SQ01.mmd))*

Việc cấp quyền và giao thiết bị do vai trò được giao thực hiện theo checklist; không tự mở toàn bộ quyền của nhân viên.

Yêu cầu liên quan FR-ORG-001 đến 008; FR-IAM-001 đến 008; FR-HR-001 đến 008; FR-AST-001 đến 008; FR-TRN-001 đến 006; FR-SYS-001 đến 008  
Quy tắc BR-ORG-01; BR-HR-01; BR-IAM-01 đến 02; BR-WF-01; BR-INV-02; BR-CER-01; BR-DATA-01; BR-DATA-03

# SQ02 Nghỉ việc thu hồi quyền và lưu lịch sử

Sơ đồ tuần tự Phân hệ HR, IAM, AST, FIN, SYS WF01

*(Hình SQ02: xem nguồn Mermaid [../diagrams/mermaid/SQ02.mmd](../diagrams/mermaid/SQ02.mmd))*

Khóa tài khoản không xóa hồ sơ lao động, công nợ hay lịch sử bàn giao.

Yêu cầu liên quan FR-IAM-001 đến 008; FR-HR-001 đến 008; FR-FIN-001 đến 008; FR-AST-001 đến 008; FR-SYS-001 đến 008  
Quy tắc BR-HR-01; BR-IAM-01 đến 02; BR-WF-01 đến 02; BR-FIN-01 đến 02; BR-INV-02; BR-DATA-01; BR-DATA-03; BR-INT-01

# SQ03 Chốt công tính lương và chi trả

Sơ đồ tuần tự Phân hệ TIME, PAY, FIN, SYS WF02

*(Hình SQ03: xem nguồn Mermaid [../diagrams/mermaid/SQ03.mmd](../diagrams/mermaid/SQ03.mmd))*

Giờ hiện diện, giờ làm thêm đã duyệt và giờ phân bổ dự án là các đại lượng khác nhau.

Yêu cầu liên quan FR-TIME-001 đến 008; FR-PAY-001 đến 008; FR-FIN-001 đến 008; FR-SYS-001 đến 008  
Quy tắc BR-WF-01 đến 02; BR-TIME-01 đến 02; BR-PAY-01; BR-FIN-01 đến 02; BR-INT-01; BR-DATA-03

# SQ04 Mua sắm nhận từng phần và đối chiếu chi

Sơ đồ tuần tự Phân hệ PUR, FIN, INV, AST, SYS WF03

*(Hình SQ04: xem nguồn Mermaid [../diagrams/mermaid/SQ04.mmd](../diagrams/mermaid/SQ04.mmd))*

Thanh toán tạm ứng theo điều khoản được duyệt là nhánh riêng; nhận một phần không đóng toàn bộ đơn mua.

Yêu cầu liên quan FR-FIN-001 đến 008; FR-AST-001 đến 008; FR-INV-001 đến 008; FR-PUR-001 đến 008; FR-SYS-001 đến 008  
Quy tắc BR-WF-01 đến 02; BR-FIN-01 đến 02; BR-INV-01 đến 02; BR-PUR-01; BR-INT-01; BR-DATA-03

# SQ05 Tiếp nhận xác minh giấy kiểm định hiệu chuẩn

Sơ đồ tuần tự Phân hệ AST, EQC, DOC, SYS WF04

*(Hình SQ05: xem nguồn Mermaid [../diagrams/mermaid/SQ05.mmd](../diagrams/mermaid/SQ05.mmd))*

Hồ sơ mới hiệu lực tương lai không thay giấy cũ sớm. Phê duyệt hồ sơ và đánh giá sử dụng là hai thao tác riêng.

Yêu cầu liên quan FR-AST-001 đến 008; FR-DOC-001 đến 008; FR-EQC-001 đến 012; FR-SYS-001 đến 008  
Quy tắc BR-WF-01 đến 02; BR-INV-02; BR-DOC-01; BR-EQC-01 đến 07; BR-DATA-03

# SQ06 Kiểm tra thiết bị khi đặt lịch và bắt đầu

Sơ đồ tuần tự Phân hệ AST, EQC, IAM, SYS WF04

*(Hình SQ06: xem nguồn Mermaid [../diagrams/mermaid/SQ06.mmd](../diagrams/mermaid/SQ06.mmd))*

Giấy hết hạn hoặc bị thu hồi sau đặt lịch vẫn làm chặn lúc bắt đầu. Nhắc hạn không thay cho kiểm tra trực tiếp.

Yêu cầu liên quan FR-IAM-001 đến 008; FR-AST-001 đến 008; FR-EQC-001 đến 012; FR-SYS-001 đến 008  
Quy tắc BR-IAM-01 đến 02; BR-WF-01; BR-INV-02; BR-EQC-01 đến 07; BR-DATA-01; BR-DATA-03

# SQ07 Soạn xem trước và duyệt email

Sơ đồ tuần tự Phân hệ HR, CRM, EML, DOC, SYS WF05

*(Hình SQ07: xem nguồn Mermaid [../diagrams/mermaid/SQ07.mmd](../diagrams/mermaid/SQ07.mmd))*

Sửa nội dung, tệp hoặc danh sách sau duyệt phải duyệt lại. Xem trước theo từng người, không gửi tệp cá nhân chung.

Yêu cầu liên quan FR-HR-001 đến 008; FR-DOC-001 đến 008; FR-CRM-001 đến 008; FR-EML-001 đến 012; FR-SYS-001 đến 008  
Quy tắc BR-HR-01; BR-WF-01 đến 02; BR-DOC-01; BR-EML-01 đến 05; BR-DATA-03

# SQ08 Worker gửi email và xử lý kết quả chưa rõ

Sơ đồ tuần tự Phân hệ EML, SYS WF05

*(Hình SQ08: xem nguồn Mermaid [../diagrams/mermaid/SQ08.mmd](../diagrams/mermaid/SQ08.mmd))*

Tiếp nhận không đồng nghĩa phát thành công hoặc đã đọc. Không bảo đảm tuyệt đối chỉ gửi một lần qua dịch vụ ngoài.

Yêu cầu liên quan FR-EML-001 đến 012; FR-SYS-001 đến 008  
Quy tắc BR-WF-01; BR-EML-01 đến 05; BR-DATA-03

# SQ09 Đào tạo và ghi nhận chứng chỉ hợp lệ

Sơ đồ tuần tự Phân hệ TRN, CER, HR, FIN, SYS WF06

*(Hình SQ09: xem nguồn Mermaid [../diagrams/mermaid/SQ09.mmd](../diagrams/mermaid/SQ09.mmd))*

Người kiêm nhiệm được đánh giá theo từng vị trí và thời điểm tham chiếu.

Yêu cầu liên quan FR-HR-001 đến 008; FR-FIN-001 đến 008; FR-CER-001 đến 006; FR-TRN-001 đến 006; FR-SYS-001 đến 008  
Quy tắc BR-HR-01; BR-WF-01 đến 02; BR-FIN-01 đến 02; BR-CER-01; BR-INT-01; BR-DATA-03

# SQ10 Khiếu nại và hành động khắc phục

Sơ đồ tuần tự Phân hệ CRM, CASE, RSK, PRJ, EML, SYS WF07

*(Hình SQ10: xem nguồn Mermaid [../diagrams/mermaid/SQ10.mmd](../diagrams/mermaid/SQ10.mmd))*

Ghi chú nội bộ không phát cho người gửi. Đóng hành động cần đánh giá hiệu quả; liên kết rủi ro nhiều nhiều cần thiết kế bổ sung.

Yêu cầu liên quan FR-PRJ-001 đến 008; FR-RSK-001 đến 006; FR-CRM-001 đến 008; FR-CASE-001 đến 008; FR-EML-001 đến 012; FR-SYS-001 đến 008  
Quy tắc BR-WF-01; BR-TIME-02; BR-EML-01 đến 05; BR-CASE-01; BR-RSK-01; BR-DATA-03

# SQ11 Phát hành và tải văn bản đúng quyền

Sơ đồ tuần tự Phân hệ DOC, IAM, SYS WF08

*(Hình SQ11: xem nguồn Mermaid [../diagrams/mermaid/SQ11.mmd](../diagrams/mermaid/SQ11.mmd))*

Bản phát hành giữ nguyên nội dung; thay đổi bằng phiên bản hoặc văn bản thay thế.

Yêu cầu liên quan FR-IAM-001 đến 008; FR-DOC-001 đến 008; FR-SYS-001 đến 008  
Quy tắc BR-IAM-01 đến 02; BR-WF-01 đến 02; BR-DOC-01; BR-DATA-01; BR-DATA-03

# SQ12 Kiểm kê và điều chỉnh số dư kho

Sơ đồ tuần tự Phân hệ INV, FIN, DOC, SYS WF09

*(Hình SQ12: xem nguồn Mermaid [../diagrams/mermaid/SQ12.mmd](../diagrams/mermaid/SQ12.mmd))*

Danh mục hiện có Stock_Count ở mức đầu đợt; dòng kiểm kê cần bổ sung trong thiết kế vật lý.

Yêu cầu liên quan FR-FIN-001 đến 008; FR-INV-001 đến 008; FR-DOC-001 đến 008; FR-SYS-001 đến 008  
Quy tắc BR-WF-01 đến 02; BR-FIN-01 đến 02; BR-INV-01 đến 02; BR-DOC-01; BR-INT-01; BR-DATA-03

# SQ13 Dự án thay đổi phạm vi và nghiệm thu

Sơ đồ tuần tự Phân hệ PRJ, FIN, RSK, DOC, SYS WF10

*(Hình SQ13: xem nguồn Mermaid [../diagrams/mermaid/SQ13.mmd](../diagrams/mermaid/SQ13.mmd))*

Hoàn thành công việc không tự đồng nghĩa đã nghiệm thu dự án. Phụ thuộc công việc cần bảng liên kết riêng.

Yêu cầu liên quan FR-FIN-001 đến 008; FR-DOC-001 đến 008; FR-PRJ-001 đến 008; FR-RSK-001 đến 006; FR-SYS-001 đến 008  
Quy tắc BR-WF-01 đến 02; BR-TIME-02; BR-FIN-01 đến 02; BR-DOC-01; BR-RSK-01; BR-INT-01; BR-DATA-03

# AC00 Hoạt động tổng thể và các nhóm nghiệp vụ

Sơ đồ hoạt động Phân hệ ORG, IAM, HR, TIME, PAY, FIN, PUR, INV, AST, EQC, DOC, CER, TRN, PRJ, RSK, CRM, CASE, EML, SYS

*(Hình AC00: xem nguồn Mermaid [../diagrams/mermaid/AC00.mmd](../diagrams/mermaid/AC00.mmd))*

Ba nhánh là lựa chọn nhóm nghiệp vụ. Một thao tác không bắt buộc chạy qua tất cả phân hệ. ORG IAM là nền tảng quyền và tổ chức.

Yêu cầu liên quan FR-ORG-001 đến 008; FR-IAM-001 đến 008; FR-HR-001 đến 008; FR-TIME-001 đến 008; FR-PAY-001 đến 008; FR-FIN-001 đến 008; FR-AST-001 đến 008; FR-INV-001 đến 008; FR-PUR-001 đến 008; FR-DOC-001 đến 008; FR-CER-001 đến 006; FR-TRN-001 đến 006; FR-PRJ-001 đến 008; FR-RSK-001 đến 006; FR-CRM-001 đến 008; FR-CASE-001 đến 008; FR-EQC-001 đến 012; FR-EML-001 đến 012; FR-SYS-001 đến 008  
Quy tắc BR-ORG-01; BR-HR-01; BR-IAM-01 đến 02; BR-WF-01 đến 02; BR-TIME-01 đến 02; BR-PAY-01; BR-FIN-01 đến 02; BR-INV-01 đến 02; BR-PUR-01; BR-DOC-01; BR-CER-01; BR-EQC-01 đến 07; BR-EML-01 đến 05; BR-CASE-01; BR-RSK-01; BR-DATA-01; BR-DATA-03; BR-INT-01

# AC01 Tiếp nhận và nghỉ việc

Sơ đồ hoạt động Phân hệ ORG, HR, IAM, AST, FIN, TRN, SYS WF01

*(Hình AC01: xem nguồn Mermaid [../diagrams/mermaid/AC01.mmd](../diagrams/mermaid/AC01.mmd))*

Fork thể hiện các đầu việc có thể chạy song song. Việc thu hồi quyền tuân ngày hiệu lực và không chờ xóa hồ sơ lao động.

Yêu cầu liên quan FR-ORG-001 đến 008; FR-IAM-001 đến 008; FR-HR-001 đến 008; FR-FIN-001 đến 008; FR-AST-001 đến 008; FR-TRN-001 đến 006; FR-SYS-001 đến 008  
Quy tắc BR-ORG-01; BR-HR-01; BR-IAM-01 đến 02; BR-WF-01 đến 02; BR-FIN-01 đến 02; BR-INV-02; BR-CER-01; BR-DATA-01; BR-DATA-03; BR-INT-01

# AC02 Từ lượt công tới lương và chi trả

Sơ đồ hoạt động Phân hệ TIME, PAY, FIN, SYS WF02

*(Hình AC02: xem nguồn Mermaid [../diagrams/mermaid/AC02.mmd](../diagrams/mermaid/AC02.mmd))*

Kỳ đã khóa giữ nguyên. Giờ ngoài ca không tự trở thành làm thêm được tính lương.

Yêu cầu liên quan FR-TIME-001 đến 008; FR-PAY-001 đến 008; FR-FIN-001 đến 008; FR-SYS-001 đến 008  
Quy tắc BR-WF-01 đến 02; BR-TIME-01 đến 02; BR-PAY-01; BR-FIN-01 đến 02; BR-INT-01; BR-DATA-03

# AC03 Nhu cầu mua nhận hàng và thanh toán

Sơ đồ hoạt động Phân hệ PUR, FIN, INV, AST, SYS WF03

*(Hình AC03: xem nguồn Mermaid [../diagrams/mermaid/AC03.mmd](../diagrams/mermaid/AC03.mmd))*

Nhập kho chuyển thành tài sản phải liên kết nguồn để tránh ghi giá trị hai lần. Tạm ứng thực hiện theo nhánh điều khoản đã duyệt riêng.

Yêu cầu liên quan FR-FIN-001 đến 008; FR-AST-001 đến 008; FR-INV-001 đến 008; FR-PUR-001 đến 008; FR-SYS-001 đến 008  
Quy tắc BR-WF-01 đến 02; BR-FIN-01 đến 02; BR-INV-01 đến 02; BR-PUR-01; BR-INT-01; BR-DATA-03

# AC04 Thực hiện lại kiểm định hoặc hiệu chuẩn

Sơ đồ hoạt động Phân hệ AST, EQC, PUR, DOC, EML, SYS WF04

*(Hình AC04: xem nguồn Mermaid [../diagrams/mermaid/AC04.mmd](../diagrams/mermaid/AC04.mmd))*

Đang thực hiện lại không kéo dài giấy cũ. Hồ sơ mới hiệu lực tương lai chỉ tham gia đánh giá từ thời điểm hiệu lực.

Yêu cầu liên quan FR-AST-001 đến 008; FR-PUR-001 đến 008; FR-DOC-001 đến 008; FR-EQC-001 đến 012; FR-EML-001 đến 012; FR-SYS-001 đến 008  
Quy tắc BR-WF-01 đến 02; BR-INV-02; BR-PUR-01; BR-DOC-01; BR-EQC-01 đến 07; BR-EML-01 đến 05; BR-DATA-03

# AC05 Soạn và phát hành thông báo email

Sơ đồ hoạt động Phân hệ HR, CRM, EML, DOC, SYS WF05

*(Hình AC05: xem nguồn Mermaid [../diagrams/mermaid/AC05.mmd](../diagrams/mermaid/AC05.mmd))*

Gửi thử có đánh dấu riêng và không hoàn tất đợt gửi chính. Sửa từ mẫu không sửa mẫu gốc.

Yêu cầu liên quan FR-HR-001 đến 008; FR-DOC-001 đến 008; FR-CRM-001 đến 008; FR-EML-001 đến 012; FR-SYS-001 đến 008  
Quy tắc BR-HR-01; BR-WF-01 đến 02; BR-DOC-01; BR-EML-01 đến 05; BR-DATA-03

# AC06 Đào tạo và đáp ứng yêu cầu năng lực

Sơ đồ hoạt động Phân hệ HR, CER, TRN, FIN, SYS WF06

*(Hình AC06: xem nguồn Mermaid [../diagrams/mermaid/AC06.mmd](../diagrams/mermaid/AC06.mmd))*

Ghi nhận giờ học hoặc hoàn thành khóa không tự xác nhận chứng chỉ hợp lệ.

Yêu cầu liên quan FR-HR-001 đến 008; FR-FIN-001 đến 008; FR-CER-001 đến 006; FR-TRN-001 đến 006; FR-SYS-001 đến 008  
Quy tắc BR-HR-01; BR-WF-01 đến 02; BR-FIN-01 đến 02; BR-CER-01; BR-INT-01; BR-DATA-03

# AC07 Khiếu nại sự cố và hành động khắc phục

Sơ đồ hoạt động Phân hệ CRM, CASE, RSK, PRJ, DOC, EML, SYS WF07

*(Hình AC07: xem nguồn Mermaid [../diagrams/mermaid/AC07.mmd](../diagrams/mermaid/AC07.mmd))*

Đóng khiếu nại và đóng hành động khắc phục là kết quả riêng; hành động chưa đạt vẫn được theo dõi sau phản hồi khiếu nại. Luồng đánh giá hiệu quả xem AC15.

Yêu cầu liên quan FR-DOC-001 đến 008; FR-PRJ-001 đến 008; FR-RSK-001 đến 006; FR-CRM-001 đến 008; FR-CASE-001 đến 008; FR-EML-001 đến 012; FR-SYS-001 đến 008  
Quy tắc BR-WF-01 đến 02; BR-TIME-02; BR-DOC-01; BR-EML-01 đến 05; BR-CASE-01; BR-RSK-01; BR-DATA-03

# AC08 Phát hành văn bản và xác nhận đã đọc

Sơ đồ hoạt động Phân hệ DOC, IAM, SYS WF08

*(Hình AC08: xem nguồn Mermaid [../diagrams/mermaid/AC08.mmd](../diagrams/mermaid/AC08.mmd))*

Phê duyệt nghiệp vụ, ký và phát hành có trạng thái riêng. Bản cũ vẫn truy xuất được.

Yêu cầu liên quan FR-IAM-001 đến 008; FR-DOC-001 đến 008; FR-SYS-001 đến 008  
Quy tắc BR-IAM-01 đến 02; BR-WF-01 đến 02; BR-DOC-01; BR-DATA-01; BR-DATA-03

# AC09 Kiểm kê và điều chỉnh kho

Sơ đồ hoạt động Phân hệ INV, FIN, DOC, SYS WF09

*(Hình AC09: xem nguồn Mermaid [../diagrams/mermaid/AC09.mmd](../diagrams/mermaid/AC09.mmd))*

Không sửa trực tiếp số tồn. Giao dịch phát sinh trong thời gian kiểm kê phải được đối chiếu theo mốc.

Yêu cầu liên quan FR-FIN-001 đến 008; FR-INV-001 đến 008; FR-DOC-001 đến 008; FR-SYS-001 đến 008  
Quy tắc BR-WF-01 đến 02; BR-FIN-01 đến 02; BR-INV-01 đến 02; BR-DOC-01; BR-INT-01; BR-DATA-03

# AC10 Dự án đề án và nghiệm thu

Sơ đồ hoạt động Phân hệ PRJ, FIN, PUR, RSK, DOC, SYS WF10

*(Hình AC10: xem nguồn Mermaid [../diagrams/mermaid/AC10.mmd](../diagrams/mermaid/AC10.mmd))*

Quan hệ phụ thuộc công việc không đồng nhất với quan hệ công việc cha con; cần thiết kế bảng phụ thuộc riêng.

Yêu cầu liên quan FR-FIN-001 đến 008; FR-PUR-001 đến 008; FR-DOC-001 đến 008; FR-PRJ-001 đến 008; FR-RSK-001 đến 006; FR-SYS-001 đến 008  
Quy tắc BR-WF-01 đến 02; BR-TIME-02; BR-FIN-01 đến 02; BR-PUR-01; BR-DOC-01; BR-RSK-01; BR-INT-01; BR-DATA-03

# AC11 Thay đổi cơ cấu có ngày hiệu lực

Sơ đồ hoạt động Phân hệ ORG, HR, IAM, SYS

*(Hình AC11: xem nguồn Mermaid [../diagrams/mermaid/AC11.mmd](../diagrams/mermaid/AC11.mmd))*

Không sửa tên đơn vị lịch sử của chứng từ phát hành; quy trình đang chạy giữ phiên bản đã xác định.

Yêu cầu liên quan FR-ORG-001 đến 008; FR-IAM-001 đến 008; FR-HR-001 đến 008; FR-SYS-001 đến 008  
Quy tắc BR-ORG-01; BR-HR-01; BR-IAM-01 đến 02; BR-WF-01; BR-DATA-01; BR-DATA-03

# AC12 Kiểm tra quyền tại API và tải dữ liệu

Sơ đồ hoạt động Phân hệ IAM, DOC, SYS

*(Hình AC12: xem nguồn Mermaid [../diagrams/mermaid/AC12.mmd](../diagrams/mermaid/AC12.mmd))*

Mỗi nhánh từ chối kết thúc yêu cầu hiện tại. Người quản trị kỹ thuật không mặc nhiên có quyền lương hoặc hồ sơ hạn chế.

Yêu cầu liên quan FR-IAM-001 đến 008; FR-DOC-001 đến 008; FR-SYS-001 đến 008  
Quy tắc BR-IAM-01 đến 02; BR-WF-01 đến 02; BR-DOC-01; BR-DATA-01; BR-DATA-03

# AC13 Đánh giá hiệu lực giấy tờ và quyền sử dụng

Sơ đồ hoạt động Phân hệ AST, EQC, DOC, IAM, SYS

*(Hình AC13: xem nguồn Mermaid [../diagrams/mermaid/AC13.mmd](../diagrams/mermaid/AC13.mmd))*

Khoảng đầu bao gồm cuối loại trừ theo quy tắc cần chốt D16. Trường hợp bộ yêu cầu rỗng chỉ hợp lệ khi cấu hình xác nhận không bắt buộc giấy. Kiểm tra lại lúc bắt đầu.

Yêu cầu liên quan FR-IAM-001 đến 008; FR-AST-001 đến 008; FR-DOC-001 đến 008; FR-EQC-001 đến 012; FR-SYS-001 đến 008  
Quy tắc BR-IAM-01 đến 02; BR-WF-01 đến 02; BR-INV-02; BR-DOC-01; BR-EQC-01 đến 07; BR-DATA-01; BR-DATA-03

# AC14 Xử lý hàng đợi email và đối soát

Sơ đồ hoạt động Phân hệ EML, SYS

*(Hình AC14: xem nguồn Mermaid [../diagrams/mermaid/AC14.mmd](../diagrams/mermaid/AC14.mmd))*

Sự kiện xác nhận phát có thể tới sau và chỉ cập nhật khi nhà cung cấp hỗ trợ. Lỗi chưa rõ không tự gửi lại vô điều kiện. Xử lý callback là giao dịch độc lập, xem SQ08.

Yêu cầu liên quan FR-EML-001 đến 012; FR-SYS-001 đến 008  
Quy tắc BR-WF-01; BR-EML-01 đến 05; BR-DATA-03

# AC15 Rủi ro và kiểm tra hiệu quả khắc phục

Sơ đồ hoạt động Phân hệ RSK, PRJ, FIN, DOC, SYS

*(Hình AC15: xem nguồn Mermaid [../diagrams/mermaid/AC15.mmd](../diagrams/mermaid/AC15.mmd))*

Có thể khởi tạo từ sự cố hoặc khiếu nại. Hoàn thành công việc chưa đủ để đóng hành động nếu chưa kiểm tra hiệu quả.

Yêu cầu liên quan FR-FIN-001 đến 008; FR-DOC-001 đến 008; FR-PRJ-001 đến 008; FR-RSK-001 đến 006; FR-SYS-001 đến 008  
Quy tắc BR-WF-01 đến 02; BR-TIME-02; BR-FIN-01 đến 02; BR-DOC-01; BR-RSK-01; BR-INT-01; BR-DATA-03
