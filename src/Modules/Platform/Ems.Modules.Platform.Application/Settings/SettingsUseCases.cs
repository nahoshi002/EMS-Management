using System.Globalization;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Settings;
using Ems.Modules.Platform.Domain;
using Ems.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Platform.Application.Settings;

// Module cấu hình (quyết định chủ dự án 2026-11-23): sửa tham số tích hợp trên màn hình, lưu CSDL, áp dụng ngay, ưu tiên hơn biến môi trường; khóa bí mật
// mã hóa bằng khóa chủ; mọi lần sửa ghi nhật ký (không ghi giá trị bí mật); quyền riêng, nhạy cảm.

/// <param name="Value">Giá trị đang áp dụng (bí mật: luôn null – chỉ báo <paramref name="IsSet"/>).</param>
/// <param name="Source">Screen (màn hình Cấu hình), Environment (biến môi trường/appsettings), Default (mặc định), None (chưa đặt).</param>
public sealed record SettingItemDto(string Key, string Label, string Kind, string? Description, string? Value, bool IsSet, string Source, string EnvironmentName,
    string? Default, IReadOnlyList<string>? Options, int? Min, int? Max);

public sealed record SettingGroupDto(string Group, string Description, IReadOnlyList<SettingItemDto> Items);

/// <param name="MasterKeyConfigured">Đã đặt Settings__MasterKey – chưa đặt thì không lưu được giá trị bí mật trên màn hình.</param>
public sealed record SystemSettingsDto(bool MasterKeyConfigured, IReadOnlyList<SettingGroupDto> Groups);

/// <summary>Một thay đổi: <paramref name="Reset"/> = bỏ giá trị trên màn hình (dùng lại biến môi trường / mặc định); bí mật để trống + không Reset = giữ nguyên.</summary>
public sealed record SettingChange(string Key, string? Value, bool Reset = false);

[RequirePermission(PlatformPermissions.Setting.Read)]
public sealed record GetSystemSettingsQuery : IQuery<SystemSettingsDto>;

[RequirePermission(PlatformPermissions.Setting.Manage)]
public sealed record SaveSystemSettingsCommand(IReadOnlyList<SettingChange> Changes) : ICommand<SystemSettingsDto>;

internal sealed class SettingsHandlers(IPlatformDbContext db, ICurrentUser currentUser, ISettingsSecrets secrets,
    ISettingsReloader reloader, IHostAddressResolver resolver, IPermissionService permissions) :
    IQueryHandler<GetSystemSettingsQuery, SystemSettingsDto>,
    ICommandHandler<SaveSystemSettingsCommand, SystemSettingsDto>
{
    public async Task<Result<SystemSettingsDto>> Handle(GetSystemSettingsQuery query, CancellationToken cancellationToken) =>
        await ViewAsync(cancellationToken);

    public async Task<Result<SystemSettingsDto>> Handle(SaveSystemSettingsCommand command, CancellationToken cancellationToken)
    {
        if (command.Changes.Count == 0) return await ViewAsync(cancellationToken);
        // Chốt bảo mật 2026-12-06: khóa bí mật / địa chỉ dịch vụ ngoài / máy chủ thư cần thêm quyền riêng (cấu hình áp dụng toàn hệ thống).
        if (command.Changes.Any(c => SettingCatalog.Find(c.Key) is { } d && IsIntegrationKey(d))
            && !await permissions.HasPermissionAsync(PlatformPermissions.Setting.ManageIntegration, cancellationToken))
            return Error.Forbidden("SETTINGS_INTEGRATION_FORBIDDEN", Texts.T("Đổi khóa bí mật hoặc địa chỉ dịch vụ ngoài cần quyền \"Sửa cấu hình tích hợp và khóa bí mật\"."));
        var errors = new Dictionary<string, string[]>();
        var normalized = new List<(SettingDefinition Definition, string? Value, bool Reset)>();
        foreach (var change in command.Changes)
        {
            var definition = SettingCatalog.Find(change.Key);
            if (definition is null)
            {
                errors[change.Key] = [Texts.T("Tham số không có trong danh mục cấu hình.")];
                continue;
            }
            if (change.Reset)
            {
                normalized.Add((definition, null, true));
                continue;
            }
            var value = change.Value?.Trim();
            if (string.IsNullOrEmpty(value))
            {
                // Bí mật để trống = giữ nguyên; tham số thường để trống = bỏ giá trị trên màn hình.
                if (definition.Kind != SettingKind.Secret) normalized.Add((definition, null, true));
                continue;
            }
            if (Validate(definition, value) is { } error)
            {
                errors[definition.Key] = [error];
                continue;
            }
            // Địa chỉ máy chủ EMS gọi ra ngoài kèm khóa bí mật: https, không trỏ vào mạng nội bộ (kiểm trước khi ghi, ngoài transaction).
            if (OutboundUrlGuard.IsOutbound(definition.Key) && await OutboundUrlGuard.CheckAsync(value, resolver, cancellationToken) is { } urlError)
            {
                errors[definition.Key] = [urlError];
                continue;
            }
            if (definition.Kind == SettingKind.Secret && !secrets.Available)
            {
                errors[definition.Key] = [Texts.T("Chưa đặt khóa chủ Settings__MasterKey trên máy chủ – không lưu được giá trị bí mật.")];
                continue;
            }
            normalized.Add((definition, Normalize(definition, value), false));
        }
        if (errors.Count > 0) return Error.Validation("SETTINGS_INVALID", "Có tham số không hợp lệ.", errors);

        var keys = normalized.Select(n => n.Definition.Key).ToList();
        var rows = (await db.SystemSettings.Where(s => keys.Contains(s.Key)).ToListAsync(cancellationToken)).ToDictionary(s => s.Key, StringComparer.OrdinalIgnoreCase);
        foreach (var (definition, value, _) in normalized)
        {
            if (!rows.TryGetValue(definition.Key, out var row))
            {
                if (value is null) continue;
                db.SystemSettings.Add(row = SystemSetting.Create(currentUser.CompanyId, definition.Key));
                rows[definition.Key] = row;
            }
            var secret = definition.Kind == SettingKind.Secret;
            row.Set(value is null ? null : secret ? secrets.Protect(value) : value, secret);
        }
        // FR-SYS-007: nhật ký sửa cấu hình – giá trị thường ghi đầy đủ, bí mật chỉ ghi "đã đổi"/"đã bỏ".
        db.RecordAccess("System_Setting", null, "Update", new
        {
            changes = normalized.Select(n => new
            {
                key = n.Definition.Key,
                value = n.Reset ? "(bỏ giá trị trên màn hình)" : n.Definition.Kind == SettingKind.Secret ? "(đã đổi)" : n.Value,
            }),
        });
        await db.SaveChangesAsync(cancellationToken);
        reloader.Reload();
        return await ViewAsync(cancellationToken);
    }

    /// <summary>Khóa bí mật, địa chỉ http(s) và máy chủ thư (nơi gửi mật khẩu SMTP).</summary>
    internal static bool IsIntegrationKey(SettingDefinition definition) =>
        definition.Kind is SettingKind.Secret or SettingKind.Url || definition.Key.Equals("Email:Smtp:Host", StringComparison.OrdinalIgnoreCase);

    /// <summary>Kiểm giá trị theo kiểu – để cấu hình sai không làm hỏng dịch vụ khi áp dụng ngay.</summary>
    internal static string? Validate(SettingDefinition definition, string value)
    {
        switch (definition.Kind)
        {
            case SettingKind.Number:
                if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)) return Texts.T("Phải là số nguyên.");
                if (definition.Min is { } min && n < min || definition.Max is { } max && n > max) return Texts.F("Trong khoảng {0}–{1}.", definition.Min, definition.Max);
                return null;
            case SettingKind.Boolean:
                return bool.TryParse(value, out _) ? null : Texts.T("Phải là true hoặc false.");
            case SettingKind.Url:
                return Uri.TryCreate(value, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
                    ? null : Texts.T("Phải là địa chỉ http(s) đầy đủ.");
            case SettingKind.Email:
                return System.Net.Mail.MailAddress.TryCreate(value, out _) ? null : Texts.T("Địa chỉ email không hợp lệ.");
            case SettingKind.Select:
                return definition.Options?.Contains(value, StringComparer.OrdinalIgnoreCase) == true ? null
                    : Texts.F("Chọn một trong: {0}.", string.Join(", ", definition.Options ?? []));
            default:
                return value.Length > 4000 ? Texts.T("Tối đa 4.000 ký tự.") : null;
        }
    }

    private static string Normalize(SettingDefinition definition, string value) => definition.Kind switch
    {
        SettingKind.Boolean => bool.Parse(value) ? "true" : "false",
        SettingKind.Select => definition.Options!.First(o => o.Equals(value, StringComparison.OrdinalIgnoreCase)),
        _ => value,
    };

    private async Task<SystemSettingsDto> ViewAsync(CancellationToken cancellationToken)
    {
        // Toàn hệ thống cài đặt (nguồn cấu hình đọc mọi công ty): đọc cả dòng của công ty khác để báo đúng nguồn.
        var stored = (await db.SystemSettings.IgnoreQueryFilters().AsNoTracking().Where(s => s.Value != null).Select(s => s.Key).ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        stored.UnionWith(reloader.StoredKeys());
        var groups = SettingCatalog.Groups.Select(g => new SettingGroupDto(Texts.T(g.Group), Texts.T(g.Description), SettingCatalog.All.Where(d => d.Group == g.Group).Select(d =>
        {
            var current = reloader.Current(d.Key);
            var isSet = !string.IsNullOrEmpty(current);
            var source = stored.Contains(d.Key) ? "Screen" : isSet ? "Environment" : d.Default is not null ? "Default" : "None";
            var shown = d.Kind == SettingKind.Secret ? null : isSet ? current : d.Default;
            return new SettingItemDto(d.Key, Texts.T(d.Label), d.Kind.ToString(), d.Description is null ? null : Texts.T(d.Description), shown, isSet, source, d.EnvironmentName, d.Default, d.Options, d.Min, d.Max);
        }).ToList())).ToList();
        return new SystemSettingsDto(secrets.Available, groups);
    }
}
