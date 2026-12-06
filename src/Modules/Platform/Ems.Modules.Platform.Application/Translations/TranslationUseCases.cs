using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Localization;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Platform.Domain;
using Ems.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Platform.Application.Translations;

// Màn Thư viện ngôn ngữ (ADR-0013; chủ dự án 2026-11-29: "chỉ có người có quyền mới dịch và cấu hình được"; làm 2026-12-06).
// Bản gốc nằm trong mã (máy chủ: en.json; web/app: từ điển trong mã giao diện) – bảng Translation chỉ giữ bản sửa. Áp dụng toàn hệ thống cài đặt.

/// <param name="Source">Câu tiếng Việt gốc (msgid) – khóa bản sửa là "server:" + câu này.</param>
/// <param name="Default">Bản gốc trong ngôn ngữ đang xem.</param>
public sealed record ServerTextDto(string Source, string Default);

/// <param name="Value">Bản sửa; null = đã bỏ (dùng lại bản gốc).</param>
public sealed record TranslationOverrideDto(string Language, string Key, string? Value, string RowVersion, DateTimeOffset? UpdatedAt);

/// <param name="Server">Mọi câu máy chủ (bản gốc); web/app lấy bản gốc từ từ điển trong mã giao diện.</param>
public sealed record TranslationLibraryDto(string Language, IReadOnlyList<ServerTextDto> Server, IReadOnlyList<TranslationOverrideDto> Overrides);

[RequirePermission(PlatformPermissions.Language.Manage)]
public sealed record GetTranslationLibraryQuery(string Language) : IQuery<TranslationLibraryDto>;

/// <summary>Lưu một bản sửa. <paramref name="Value"/> trống = bỏ bản sửa. <paramref name="RowVersion"/> bắt buộc khi khóa đã có dòng (If-Match).</summary>
[RequirePermission(PlatformPermissions.Language.Manage)]
public sealed record SaveTranslationCommand(string Language, string Key, string? Value, byte[]? RowVersion) : ICommand<TranslationOverrideDto>;

internal sealed class SaveTranslationValidator : AbstractValidator<SaveTranslationCommand>
{
    public SaveTranslationValidator()
    {
        RuleFor(x => x.Language).Must(l => Languages.IsSupported(l)).WithMessage(_ => Texts.T("Ngôn ngữ không được hỗ trợ."));
        RuleFor(x => x.Key).Must(Translation.IsValidKey).WithMessage(_ => Texts.T("Khóa bản dịch không hợp lệ."));
        RuleFor(x => x.Value).MaximumLength(Translation.ValueMaxLength);
    }
}

internal sealed class TranslationHandlers(IPlatformDbContext db, ICurrentUser currentUser, ITranslationCatalog catalog) :
    IQueryHandler<GetTranslationLibraryQuery, TranslationLibraryDto>,
    ICommandHandler<SaveTranslationCommand, TranslationOverrideDto>
{
    public async Task<Result<TranslationLibraryDto>> Handle(GetTranslationLibraryQuery query, CancellationToken cancellationToken)
    {
        if (Languages.Match(query.Language) is not { } language) return CommonErrors.NotFound(query.Language);
        var server = catalog.Server(language).OrderBy(e => e.Key, StringComparer.Ordinal)
            .Select(e => new ServerTextDto(e.Key, e.Value)).ToList();
        var rows = await db.Translations.AsNoTracking().Where(t => t.Language == language).OrderBy(t => t.Key).ToListAsync(cancellationToken);
        return new TranslationLibraryDto(language, server, rows.Select(ToDto).ToList());
    }

    public async Task<Result<TranslationOverrideDto>> Handle(SaveTranslationCommand command, CancellationToken cancellationToken)
    {
        var language = Languages.Match(command.Language)!;
        var key = command.Key;
        // Câu máy chủ phải có trong bản gốc – tránh bản sửa "mồ côi" không bao giờ dùng tới.
        if (key.StartsWith(Translation.ServerPrefix, StringComparison.Ordinal)
            && !catalog.Server(language).ContainsKey(key[Translation.ServerPrefix.Length..]))
            return Error.Validation("TRANSLATION_SOURCE_UNKNOWN", "Câu gốc không có trong danh mục chữ của máy chủ.");
        var value = string.IsNullOrWhiteSpace(command.Value) ? null : command.Value;
        var row = await db.Translations.FirstOrDefaultAsync(t => t.Language == language && t.Key == key, cancellationToken);
        if (row is null)
        {
            if (value is null) return Error.Validation("TRANSLATION_EMPTY", "Nhập bản dịch.");
            row = Translation.Create(currentUser.CompanyId, language, key, value);
            db.Translations.Add(row);
        }
        else
        {
            if (command.RowVersion is null) return CommonErrors.IfMatchRequired;
            var version = db.CheckAndTrackVersion(row, command.RowVersion);
            if (version.IsFailure) return version.Error;
            row.Set(value);
        }
        await db.SaveChangesAsync(cancellationToken); // Audit_Log ghi trước/sau trong cùng transaction
        catalog.Reload();
        return ToDto(row);
    }

    private static TranslationOverrideDto ToDto(Translation t) =>
        new(t.Language, t.Key, t.Value, Convert.ToBase64String(t.RowVersion), t.UpdatedAt ?? t.CreatedAt);
}
