namespace Ems.BuildingBlocks.Application.Localization;

/// <summary>
/// Ngôn ngữ giao diện lưu theo tài khoản (ADR-0013) – phân hệ IAM cài đặt. Dùng khi tạo nội dung cho người nhận (thông báo, push, email hệ thống):
/// mỗi người nhận một ngôn ngữ, không theo người thao tác. Tài khoản chưa chọn → tiếng Việt.
/// </summary>
public interface IUserLanguages
{
    Task<IReadOnlyDictionary<Guid, string>> GetAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken = default);
}

public static class UserLanguagesExtensions
{
    /// <summary>Chia người nhận theo ngôn ngữ (thiếu → tiếng Việt).</summary>
    public static async Task<IReadOnlyList<(string Language, IReadOnlyList<Guid> UserIds)>> GroupAsync(this IUserLanguages languages,
        IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken = default)
    {
        var known = await languages.GetAsync(userIds, cancellationToken);
        return userIds.Distinct()
            .GroupBy(u => known.TryGetValue(u, out var language) ? language : Languages.Default)
            .Select(g => (g.Key, (IReadOnlyList<Guid>)g.ToList()))
            .ToList();
    }
}
