using System.Text.Json;

namespace Ems.Tools.ModelGen.Config;

public sealed class ModelGenConfig
{
    public string ModelPath { get; set; } = string.Empty;
    public ExpectedCounts Expected { get; set; } = new();
    public List<TargetConfig> Targets { get; set; } = [];

    /// <summary>Khóa "Entity.Field" → danh sách giá trị trạng thái để sinh enum.</summary>
    public Dictionary<string, StatusConfig> StatusValues { get; set; } = [];

    /// <summary>Khóa "Entity.Field" → mã quyền xem trường nhạy cảm.</summary>
    public Dictionary<string, string> SensitiveFields { get; set; } = [];

    /// <summary>Khóa "Entity.Field" chỉ dùng nội bộ (vd khóa kho tệp): không đưa vào DTO trả cho client.</summary>
    public HashSet<string> InternalFields { get; set; } = [];

    /// <summary>
    /// Bảng mở rộng NGOÀI sổ 06 (thiết kế vật lý theo use case – tài liệu NAH "bảng chi tiết … được tách thêm"), mỗi bảng ghi căn cứ quyết định.
    /// Trường kỹ thuật (khóa chính, Company_ID, Created/Updated, Row_Version) được thêm tự động theo quy ước sổ 06; chỉ khai báo trường nghiệp vụ.
    /// Không tính vào số liệu kiểm tra sổ 06 (<see cref="Expected"/>).
    /// </summary>
    public List<ExtensionEntityConfig> Extensions { get; set; } = [];

    public static ModelGenConfig Load(string path) =>
        JsonSerializer.Deserialize<ModelGenConfig>(File.ReadAllText(path), new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        }) ?? throw new InvalidOperationException($"Không đọc được {path}.");

    public TargetConfig? TargetOf(string entity) => Targets.FirstOrDefault(t => t.Entities.Contains(entity));
}

public sealed class ExpectedCounts
{
    public int Entities { get; set; }
    public int Fields { get; set; }
    public int ForeignKeys { get; set; }
}

public sealed class TargetConfig
{
    public string Module { get; set; } = string.Empty;
    public string Schema { get; set; } = string.Empty;
    public List<string> Entities { get; set; } = [];

    /// <summary>
    /// Bảng → các trường xác định "hồ sơ cha" của số phiên bản khi hồ sơ cha là mã nghiệp vụ trong cùng bảng chứ không phải FK
    /// (vd Purchase_Order: các phiên bản cùng Purchase_Order_Number). Không khai báo → quy tắc mặc định (FK bắt buộc đầu tiên).
    /// </summary>
    public Dictionary<string, List<string>> VersionScope { get; set; } = [];

    public string Namespace => $"Ems.Modules.{Module}";

    public string ProjectDir(string layer) => $"src/Modules/{Module}/Ems.Modules.{Module}.{layer}";

    /// <summary>Bốn thư mục Generated/ của target (chỉ ModelGen ghi vào).</summary>
    public IEnumerable<string> GeneratedDirectories() =>
    [
        $"{ProjectDir("Domain")}/Generated",
        $"{ProjectDir("Application")}/Generated",
        $"{ProjectDir("Contracts")}/Generated",
        $"{ProjectDir("Infrastructure")}/Persistence/Generated",
    ];
}

public sealed class ExtensionEntityConfig
{
    public string Module { get; set; } = string.Empty;
    public string Schema { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Purpose { get; set; } = string.Empty;

    /// <summary>Căn cứ: mã quyết định/yêu cầu và ngày chốt (bắt buộc).</summary>
    public string Decision { get; set; } = string.Empty;

    public List<ExtensionFieldConfig> Fields { get; set; } = [];
}

public sealed class ExtensionFieldConfig
{
    public string Name { get; set; } = string.Empty;
    public string Type { get; set; } = string.Empty;
    public bool Required { get; set; }

    /// <summary>"FK" (kèm <see cref="Reference"/>) hoặc trống.</summary>
    public string Key { get; set; } = string.Empty;

    public string Reference { get; set; } = string.Empty;
    public string Meaning { get; set; } = string.Empty;
}

public sealed class StatusConfig
{
    public List<string> Values { get; set; } = [];
    public string? Note { get; set; }
}
