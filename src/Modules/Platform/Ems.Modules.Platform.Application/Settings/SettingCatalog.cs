using Ems.Modules.Platform.Contracts;
namespace Ems.Modules.Platform.Application.Settings;

/// <summary>Kiểu nhập của một tham số trên màn hình Cấu hình.</summary>
public enum SettingKind
{
    Text,
    Secret,
    Number,
    Boolean,
    Url,
    Email,
    Select,
}

/// <summary>Một tham số sửa được trên màn hình: khóa cấu hình .NET, nhóm, nhãn, kiểu, mặc định (khi không đặt ở đâu), ràng buộc.</summary>
public sealed record SettingDefinition(string Key, string Group, string Label, SettingKind Kind, string? Description = null, string? Default = null,
    IReadOnlyList<string>? Options = null, int? Min = null, int? Max = null)
{
    /// <summary>Tên biến môi trường tương ứng (Email:Smtp:Host → Email__Smtp__Host).</summary>
    public string EnvironmentName => Key.Replace(":", "__", StringComparison.Ordinal);
}

/// <summary>
/// Danh mục tham số tích hợp sửa trên màn hình (quyết định 2026-11-23). KHÔNG gồm tham số khởi động/bảo mật lõi (chuỗi kết nối, khóa ký token, OIDC, thư mục
/// tệp, khóa chủ) – các tham số đó vẫn chỉ đặt ở biến môi trường. Mặc định ghi theo mặc định của lớp Options tương ứng.
/// </summary>
public static class SettingCatalog
{
    private static readonly string[] Modes = ["Disabled", "File", "Http"];

    public static readonly IReadOnlyList<(string Group, string Description)> Groups =
    [
        ("Trình duyệt & trình ký", "Bật/tắt trình duyệt cho toàn hệ thống và chế độ trình ký văn bản. Chế độ duyệt của từng loại hồ sơ đặt ở Quy trình duyệt → Chế độ duyệt (chốt 2026-11-28)."),
        ("Văn bản báo cáo", "Phần đầu và khối ký của báo cáo, danh sách xuất PDF/Excel theo thể thức Nghị định 30/2020/NĐ-CP."),
        ("Ký số VNPT SmartCA", "Ký số văn bản và báo cáo PDF qua VNPT SmartCA (API SP769). Bệnh viện đăng ký đối tác với VNPT để nhận sp_id, sp_password; người ký xác nhận trên app VNPT SmartCA."),
        ("Email (SMTP)", "Máy chủ gửi thư của bệnh viện – đợt gửi email, thư hệ thống."),
        ("SMS", "Nhà cung cấp SMS (Viettel, VNPT, eSMS…) gửi tin chăm sóc khách hàng."),
        ("Zalo OA", "Ứng dụng Zalo (developers.zalo.me): tin Tư vấn, tin mẫu ZBS, webhook người quan tâm OA. Refresh token nhập ở Email → Tin SMS / Zalo OA."),
        ("Thông báo đẩy (app)", "Expo Push gửi thông báo lên app di động."),
        ("Máy chấm công", "Kết nối máy chấm công qua IP và theo dõi máy mất kết nối."),
        ("Chấm công khuôn mặt", "Chụp khuôn mặt khi chấm công trên app (so khớp trên máy chủ EMS). Không khớp, chưa đăng ký mặt hoặc không qua thử thách quay đầu → lượt chờ duyệt, không chặn (chốt 2026-12-06)."),
        ("Ngân hàng (chi lương)", "Kết nối API từng ngân hàng: tra tên chủ tài khoản, đẩy lệnh chi lương chờ người có thẩm quyền duyệt OTP/token trên cổng ngân hàng, đối soát kết quả (chốt 2026-12-06). Off = chỉ dùng tệp chi lương; Direct = API trực tiếp của ngân hàng; Aggregator = qua nhà cung cấp trung gian; Simulator = giả lập để thử quy trình (không chuyển tiền, bị chặn trên máy chủ Production)."),
        ("Bản đồ (Google Maps)", "Bản đồ vùng chấm công và lượt chấm GPS trên web và app."),
        ("Khảo sát hài lòng", "Đường dẫn khảo sát công khai gửi khách hàng."),
        ("Thông báo trong EMS", "Dọn thông báo đã đọc."),
        ("Cảnh báo SLA hồ sơ", "Worker nhắc chủ trì khi hồ sơ yêu cầu/khiếu nại sắp quá hạn SLA và leo thang khi đã quá hạn (chốt 2026-12-12). Hồ sơ đang tạm dừng SLA không bị nhắc."),
        ("Xuất / nhập tệp", "Giới hạn xuất danh sách, nhập dữ liệu hàng loạt."),
        ("Trợ lý AI", "Khung chat hỏi đáp cho mọi nhân viên, dùng Claude API của Anthropic (chốt 2026-12-10): trả lời cách dùng EMS theo tài liệu hướng dẫn và tra việc của chính người hỏi bằng công cụ CHỈ ĐỌC, theo đúng quyền của người đó. Không gửi lương, CCCD, tài khoản ngân hàng, dữ liệu sinh trắc. Câu hỏi được gửi tới máy chủ Anthropic (nước ngoài)."),
    ];

    public static readonly IReadOnlyList<SettingDefinition> All =
    [
        new(WorkflowSettingKeys.GlobalMode, "Trình duyệt & trình ký", "Trình duyệt (toàn hệ thống)", SettingKind.Select,
            "On = theo chế độ của từng loại hồ sơ; Off = TẮT duyệt cho mọi loại hồ sơ – bấm Trình là duyệt ngay (ghi nhật ký). Chỉ áp dụng cho hồ sơ trình sau khi đổi.",
            "On", ["On", "Off"]),
        new(WorkflowSettingKeys.DocumentSigningMode, "Trình duyệt & trình ký", "Trình ký văn bản", SettingKind.Select,
            "Optional = có bước ký, phát hành không bắt buộc đã ký; Required = phải ký (ghi nhận hoặc ký số) mới phát hành; Off = tắt bước ký.",
            "Optional", ["Optional", "Required", "Off"]),

        new("Reports:ParentOrganization", "Văn bản báo cáo", "Cơ quan chủ quản", SettingKind.Text, "Dòng trên tên bệnh viện, vd SỞ Y TẾ … (trống = không in)."),
        new("Reports:OrganizationName", "Văn bản báo cáo", "Tên cơ quan ban hành", SettingKind.Text, "Trống = tên công ty trong EMS."),
        new("Reports:OrganizationAbbreviation", "Văn bản báo cáo", "Chữ viết tắt trong ký hiệu", SettingKind.Text,
            "Vd BVHN → Số: …/BC-BVHN. Cũng là {co_quan} trong số văn bản tự động của loại văn bản do bệnh viện ban hành (vd 12/QĐ-BVHN)."),
        new("Reports:Place", "Văn bản báo cáo", "Địa danh", SettingKind.Text, "Ghi trước ngày tháng, vd Hà Nội."),
        new("Reports:SignerAuthority", "Văn bản báo cáo", "Thẩm quyền ký", SettingKind.Text, "Vd KT. GIÁM ĐỐC, TL. GIÁM ĐỐC; trống = thủ trưởng ký trực tiếp."),
        new("Reports:SignerTitle", "Văn bản báo cáo", "Chức vụ người ký", SettingKind.Text, null, "GIÁM ĐỐC"),
        new("Reports:Recipients", "Văn bản báo cáo", "Nơi nhận", SettingKind.Text, "Phân cách bằng dấu chấm phẩy.", "Ban Giám đốc;Lưu: VT"),

        new("Signing:SmartCa:Mode", "Ký số VNPT SmartCA", "Chế độ", SettingKind.Select,
            "Disabled = tắt; Fake = giả lập (chứng thư thử, KHÔNG có giá trị pháp lý – chỉ để thử quy trình); Http = ký thật qua VNPT SmartCA.", "Disabled",
            ["Disabled", "Fake", "Http"]),
        new("Signing:SmartCa:BaseUrl", "Ký số VNPT SmartCA", "Địa chỉ dịch vụ", SettingKind.Url,
            $"UAT: {Signing.SmartCaOptions.UatUrl} – Production: {Signing.SmartCaOptions.ProductionUrl}", Signing.SmartCaOptions.UatUrl),
        new("Signing:SmartCa:SpId", "Ký số VNPT SmartCA", "sp_id (tài khoản đối tác)", SettingKind.Text, "Do VNPT cấp khi bệnh viện đăng ký đối tác."),
        new("Signing:SmartCa:SpPassword", "Ký số VNPT SmartCA", "sp_password", SettingKind.Secret),
        new("Signing:SmartCa:ConfirmTimeoutSeconds", "Ký số VNPT SmartCA", "Thời gian chờ người ký xác nhận (giây)", SettingKind.Number, null, "300",
            Min: 60, Max: 900),

        new("Email:Smtp:Host", "Email (SMTP)", "Máy chủ SMTP", SettingKind.Text, "Tên máy hoặc IP, vd smtp.benhvien.vn."),
        new("Email:Smtp:Port", "Email (SMTP)", "Cổng", SettingKind.Number, "587 (STARTTLS) hoặc 465 (SSL).", "587", Min: 1, Max: 65535),
        new("Email:Smtp:EnableSsl", "Email (SMTP)", "Mã hóa SSL/TLS", SettingKind.Boolean, null, "true"),
        new("Email:Smtp:UserName", "Email (SMTP)", "Tài khoản đăng nhập SMTP", SettingKind.Text),
        new("Email:Smtp:Password", "Email (SMTP)", "Mật khẩu SMTP", SettingKind.Secret),
        new("Email:Smtp:FromAddress", "Email (SMTP)", "Địa chỉ gửi", SettingKind.Email, "Địa chỉ hiện ở ô \"Từ\" của thư."),
        new("Email:Smtp:FromName", "Email (SMTP)", "Tên người gửi", SettingKind.Text),
        new("Email:Smtp:TimeoutSeconds", "Email (SMTP)", "Thời gian chờ (giây)", SettingKind.Number, null, "30", Min: 5, Max: 300),

        new("Channels:Sms:Mode", "SMS", "Chế độ", SettingKind.Select, "Disabled = tắt; File = ghi tệp thử; Http = gửi thật qua nhà cung cấp.", "Disabled", Modes),
        new("Channels:Sms:Url", "SMS", "Địa chỉ API nhà cung cấp", SettingKind.Url),
        new("Channels:Sms:BodyTemplate", "SMS", "Mẫu thân yêu cầu (JSON)", SettingKind.Text, "Dùng {phone}, {message}, {brandname}."),
        new("Channels:Sms:Brandname", "SMS", "Brandname", SettingKind.Text),
        new("Channels:Sms:AuthHeader", "SMS", "Tên header xác thực", SettingKind.Text, "Vd Authorization."),
        new("Channels:Sms:AuthValue", "SMS", "Giá trị header xác thực (khóa API)", SettingKind.Secret),

        new("Channels:Zalo:Mode", "Zalo OA", "Chế độ", SettingKind.Select, "Http = gửi thật qua Zalo.", "Disabled", Modes),
        new("Channels:Zalo:AppId", "Zalo OA", "App ID", SettingKind.Text),
        new("Channels:Zalo:SecretKey", "Zalo OA", "Khóa bí mật ứng dụng", SettingKind.Secret,
            "Cũng là gốc khóa mã hóa token Zalo đã lưu – đổi khóa thì phải kết nối lại OA."),
        new("Channels:Zalo:WebhookSecretKey", "Zalo OA", "OA Secret Key (webhook)", SettingKind.Secret, "Ở trang Webhook của ứng dụng trên developers.zalo.me."),
        new("Channels:Zalo:InfoRequestImageUrl", "Zalo OA", "Ảnh mẫu xin thông tin", SettingKind.Url, "Ảnh https hiển thị trên mẫu \"chia sẻ thông tin\"."),

        new("Push:Mode", "Thông báo đẩy (app)", "Chế độ", SettingKind.Select, "Expo = gửi qua Expo Push (Worker cần ra internet).", "Disabled",
            ["Disabled", "File", "Expo"]),
        new("Push:AccessToken", "Thông báo đẩy (app)", "Expo access token", SettingKind.Secret, "Chỉ cần khi bật \"enhanced push security\" trên Expo."),
        new("Push:Title", "Thông báo đẩy (app)", "Tiêu đề thông báo", SettingKind.Text, null, "EMS"),

        new("Attendance:TimeClock:PullEnabled", "Máy chấm công", "Tự tải lượt chấm từ máy (IP)", SettingKind.Boolean, null, "true"),
        new("Attendance:TimeClock:PullIntervalMinutes", "Máy chấm công", "Chu kỳ tải (phút)", SettingKind.Number, null, "5", Min: 1, Max: 1440),
        new("Attendance:TimeClock:ConnectTimeoutSeconds", "Máy chấm công", "Thời gian chờ kết nối (giây)", SettingKind.Number, null, "5", Min: 1, Max: 60),
        new("Attendance:TimeClock:OfflineAfterMinutes", "Máy chấm công", "Báo mất kết nối sau (phút)", SettingKind.Number, null, "30", Min: 5, Max: 1440),
        new("Attendance:TimeClock:MonitorEnabled", "Máy chấm công", "Theo dõi máy mất kết nối", SettingKind.Boolean, null, "true"),

        new("Attendance:AdjacentShiftGapMinutes", "Phân ca", "Ca sát nhau khi cách không quá (phút)", SettingKind.Number,
            "Ca chính và ca làm thêm/trực cách nhau không quá số phút này: một lượt chấm ở giữa dùng chung làm giờ ra ca trước và giờ vào ca sau; hai lượt thì lượt sớm là giờ ra, lượt muộn là giờ vào.", "30", Min: 0, Max: 240),

        new("Attendance:MobilePunch:AllowOutsideZone", "Chấm công điện thoại", "Cho phép chấm công ngoài vùng (chờ duyệt)", SettingKind.Boolean,
            "Tắt (mặc định): lượt ngoài vùng, vị trí giả lập hoặc không lấy được vị trí bị từ chối ngay trên app. Bật: lượt vẫn được ghi và chờ quản lý duyệt. Lượt trong vùng luôn được nhận ngay.", "false"),

        new("Attendance:FacePunch:Enabled", "Chấm công khuôn mặt", "Chấm công bằng khuôn mặt", SettingKind.Boolean,
            "Bật: mọi lượt chấm trên app phải kèm ảnh khuôn mặt; người chưa có mẫu khuôn mặt được duyệt → lượt chờ duyệt (chưa đăng ký mặt).", "false"),
        new("Attendance:FacePunch:ThresholdPermille", "Chấm công khuôn mặt", "Ngưỡng giống (phần nghìn)", SettingKind.Number,
            "Độ giống (cosine × 1000) tối thiểu để coi là cùng người. Mặc định 363 theo OpenCV Zoo; tăng → chặt hơn (nhiều lượt chờ duyệt hơn).", "363", Min: 200, Max: 800),
        new("Attendance:FacePunch:RequireChallenge", "Chấm công khuôn mặt", "Bắt buộc thử thách quay đầu", SettingKind.Boolean,
            "Chụp thêm một ảnh quay đầu theo hướng máy chủ yêu cầu (chống dùng ảnh chụp sẵn). Tắt chỉ khi thử nghiệm.", "true"),

        .. Banking(),

        new("Maps:Google:ApiKey", "Bản đồ (Google Maps)", "Google Maps API key (trình duyệt)", SettingKind.Text,
            "Khóa Maps JavaScript API – giới hạn theo tên miền EMS trên Google Cloud. Khóa này được gửi tới trình duyệt nên không phải bí mật."),
        new("Maps:Google:MapId", "Bản đồ (Google Maps)", "Map ID (tùy chọn)", SettingKind.Text, "Kiểu bản đồ tạo trên Google Cloud; trống = mặc định."),

        new("Crm:Survey:PublicBaseUrl", "Khảo sát hài lòng", "Địa chỉ trang khảo sát", SettingKind.Url, "Vd https://ems.benhvien.vn/survey"),
        new("Crm:Survey:ValidDays", "Khảo sát hài lòng", "Hiệu lực đường dẫn (ngày)", SettingKind.Number, null, "14", Min: 1, Max: 90),

        new("Notifications:RetentionMonths", "Thông báo trong EMS", "Giữ thông báo đã đọc (tháng)", SettingKind.Number, null, "12", Min: 1, Max: 120),

        new("Exports:MaxRows", "Xuất / nhập tệp", "Số dòng xuất tối đa", SettingKind.Number, null, "50000", Min: 100, Max: 500000),
        new("Imports:MaxRows", "Xuất / nhập tệp", "Số dòng nhập tối đa mỗi tệp", SettingKind.Number, null, "10000", Min: 10, Max: 200000),

        new("Case:SlaAlerts:Enabled", "Cảnh báo SLA hồ sơ", "Bật cảnh báo SLA", SettingKind.Boolean, null, "true"),
        new("Case:SlaAlerts:WarningPercent", "Cảnh báo SLA hồ sơ", "Nhắc sắp quá hạn khi đã dùng (%) thời hạn", SettingKind.Number,
            "Tính trên phút làm việc của chính sách SLA, áp dụng cho cả hạn phản hồi và hạn xử lý.", "80", Min: 1, Max: 99),
        new("Case:SlaAlerts:EscalationRoleCode", "Cảnh báo SLA hồ sơ", "Vai trò nhận leo thang khi quá hạn", SettingKind.Text,
            "Mã vai trò (vd CASE, MAN). Người chủ trì luôn được báo; trống = chỉ báo chủ trì.", "CASE"),
        new("Case:SlaAlerts:IntervalMinutes", "Cảnh báo SLA hồ sơ", "Chu kỳ kiểm tra (phút)", SettingKind.Number, null, "15", Min: 1, Max: 1440),
        new(Assistant.AssistantSettings.Enabled, "Trợ lý AI", "Bật trợ lý AI", SettingKind.Boolean, "Tắt hoặc chưa có khóa API thì nút trợ lý bị ẩn với mọi người.", "false"),
        new(Assistant.AssistantSettings.ApiKey, "Trợ lý AI", "Khóa API Claude (Anthropic)", SettingKind.Secret,
            "Tạo ở console.anthropic.com (tài khoản của bệnh viện). Có thể đặt bằng biến môi trường Assistant__ApiKey thay cho màn hình."),
        new(Assistant.AssistantSettings.Model, "Trợ lý AI", "Mô hình", SettingKind.Select,
            "claude-opus-5-5 = mạnh nhất (mặc định); claude-sonnet-5-5 = nhanh, rẻ hơn khoảng một nửa; claude-haiku-5-5 = rẻ nhất.", Assistant.AssistantSettings.DefaultModel,
            [.. Assistant.AssistantSettings.Models]),
        new(Assistant.AssistantSettings.DailyLimit, "Trợ lý AI", "Số câu hỏi mỗi người mỗi ngày", SettingKind.Number, "Tính theo ngày giờ Việt Nam.", "50", Min: 1, Max: 1000),
    ];

    /// <summary>Nhãn tham số theo ngân hàng – viết nguyên văn để bộ dịch (ADR-0013) tra được bản tiếng Anh.</summary>
    private static Dictionary<string, string[]> BankLabels => new() // property: "All" khởi tạo trước theo thứ tự khai báo
    {
        ["VBA"] = ["Agribank – kênh kết nối", "Agribank – nhà cung cấp trung gian", "Agribank – địa chỉ API", "Agribank – mã khách hàng / client id", "Agribank – khóa bí mật", "Agribank – tài khoản nguồn chi lương", "Agribank – thời gian chờ (giây)"],
        ["CTG"] = ["VietinBank – kênh kết nối", "VietinBank – nhà cung cấp trung gian", "VietinBank – địa chỉ API", "VietinBank – mã khách hàng / client id", "VietinBank – khóa bí mật", "VietinBank – tài khoản nguồn chi lương", "VietinBank – thời gian chờ (giây)"],
        ["BIDV"] = ["BIDV – kênh kết nối", "BIDV – nhà cung cấp trung gian", "BIDV – địa chỉ API", "BIDV – mã khách hàng / client id", "BIDV – khóa bí mật", "BIDV – tài khoản nguồn chi lương", "BIDV – thời gian chờ (giây)"],
        ["VCB"] = ["Vietcombank – kênh kết nối", "Vietcombank – nhà cung cấp trung gian", "Vietcombank – địa chỉ API", "Vietcombank – mã khách hàng / client id", "Vietcombank – khóa bí mật", "Vietcombank – tài khoản nguồn chi lương", "Vietcombank – thời gian chờ (giây)"],
    };

    /// <summary>Tham số kết nối của 4 ngân hàng trong danh mục (Banking:&lt;mã&gt;:…) – đọc bởi BankGateway.</summary>
    private static IEnumerable<SettingDefinition> Banking()
    {
        const string group = "Ngân hàng (chi lương)";
        foreach (var bank in Ems.SharedKernel.Banking.BankCatalog.All)
        {
            var key = $"Banking:{bank.Code}:";
            var l = BankLabels[bank.Code];
            yield return new(key + "Mode", group, l[0], SettingKind.Select,
                "Off = tắt (chỉ tệp chi lương); Direct = API trực tiếp; Aggregator = qua trung gian; Simulator = giả lập.", "Off",
                ["Off", "Direct", "Aggregator", "Simulator"]);
            yield return new(key + "Provider", group, l[1], SettingKind.Text, "Chỉ dùng với Aggregator: tên bộ kết nối của nhà cung cấp.");
            yield return new(key + "BaseUrl", group, l[2], SettingKind.Url, "Theo tài liệu kết nối ngân hàng/nhà cung cấp cấp cho bệnh viện.");
            yield return new(key + "ClientId", group, l[3], SettingKind.Text);
            yield return new(key + "ClientSecret", group, l[4], SettingKind.Secret);
            yield return new(key + "DebitAccount", group, l[5], SettingKind.Text, "Tài khoản của bệnh viện dùng để chi lương.");
            yield return new(key + "TimeoutSeconds", group, l[6], SettingKind.Number, null, "30", Min: 5, Max: 300);
        }
    }

    public static SettingDefinition? Find(string key) => All.FirstOrDefault(d => d.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
}
