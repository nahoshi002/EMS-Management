using System.Text.Json;

namespace Ems.BuildingBlocks.Web.Http;

/// <summary>Đọc trường JSON tự do trong body an toàn trước bước kiểm tra dữ liệu.</summary>
public static class JsonBody
{
    /// <summary>
    /// Nội dung JSON gốc của trường; thiếu trường (Undefined) hoặc null → chuỗi rỗng để validator/parser báo 400
    /// thay vì <see cref="JsonElement.GetRawText"/> ném lỗi 500.
    /// </summary>
    public static string RawText(JsonElement element) =>
        element.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null ? string.Empty : element.GetRawText();
}
