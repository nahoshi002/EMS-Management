using Ems.BuildingBlocks.Application.DataCorrection;
using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.SharedKernel.Results;
using FluentValidation;

namespace Ems.Modules.Platform.Application.Override;

// Công cụ quản trị dữ liệu vượt quyền (chốt 2026-11-28, ADR-0009). Mức 1 tra cứu (chỉ đọc), mức 3 sửa trường/trạng thái.
// Mọi thao tác bắt buộc lý do; mở bản ghi và sửa đều ghi Audit_Log "Admin_Override.*". Không có thao tác xóa.
// Các request đánh dấu AllowAuthenticated vì mức trên bao gồm mức dưới – quyền được kiểm trong handler (OverrideAccess).

public sealed record OverrideTableDto(string Key, string Schema, string Table, string Module, string Purpose, string? ReadOnlyReason,
    string? RequiredPermission, bool Accessible);

/// <param name="Masked">Không đủ quyền xem giá trị (vd số định danh) – hiện "••••••", không sửa được.</param>
public sealed record OverrideFieldDto(string Column, string Label, string Kind, bool Nullable, int? MaxLength, IReadOnlyList<string>? Options,
    string? Reference, bool Editable, bool Masked);

public sealed record OverrideRowDto(Guid Id, string Summary, string? Status);

/// <param name="ProtectedReason">Khác null: không được sửa dòng này (tự bảo vệ, bảng chỉ xem…).</param>
public sealed record OverrideRecordDto(OverrideTableDto Table, Guid Id, string RowVersion, IReadOnlyList<OverrideFieldDto> Fields,
    IReadOnlyDictionary<string, string?> Values, string? ProtectedReason) : Ems.SharedKernel.Contracts.IVersionedDto;

[AllowAuthenticated]
public sealed record ListOverrideTablesQuery : IQuery<IReadOnlyList<OverrideTableDto>>;

[AllowAuthenticated]
public sealed record SearchOverrideRecordsQuery(string Table, string? Search) : IQuery<IReadOnlyList<OverrideRowDto>>;

/// <summary>Mở một bản ghi – ghi nhật ký Admin_Override.Read kèm lý do tra cứu.</summary>
[AllowAuthenticated]
public sealed record GetOverrideRecordQuery(string Table, Guid Id, string Reason) : IQuery<OverrideRecordDto>;

/// <summary>Mức 3: sửa các cột (giá trị chuỗi theo quy ước của công cụ) với Row_Version mong đợi và lý do.</summary>
[AllowAuthenticated]
public sealed record UpdateOverrideRecordCommand(string Table, Guid Id, byte[] RowVersion, IReadOnlyDictionary<string, string?> Changes, string Reason)
    : ICommand<OverrideRecordDto>;

internal sealed class GetOverrideRecordValidator : AbstractValidator<GetOverrideRecordQuery>
{
    public GetOverrideRecordValidator()
    {
        RuleFor(x => x.Table).RequiredText(200);
        RuleFor(x => x.Reason).Reason(1000);
    }
}

internal sealed class UpdateOverrideRecordValidator : AbstractValidator<UpdateOverrideRecordCommand>
{
    public UpdateOverrideRecordValidator()
    {
        RuleFor(x => x.Table).RequiredText(200);
        RuleFor(x => x.Reason).Reason(1000);
        RuleFor(x => x.Changes).Must(c => c is { Count: > 0 and <= 50 }).WithMessage(_ => Texts.T("Cần ít nhất một trường thay đổi (tối đa 50)."));
    }
}

internal sealed class DataOverrideHandlers(IEnumerable<IDataCorrectionSource> sources, OverrideAccess access,
    IEnumerable<IPermissionDefinitionProvider> permissionProviders) :
    IQueryHandler<ListOverrideTablesQuery, IReadOnlyList<OverrideTableDto>>,
    IQueryHandler<SearchOverrideRecordsQuery, IReadOnlyList<OverrideRowDto>>,
    IQueryHandler<GetOverrideRecordQuery, OverrideRecordDto>,
    ICommandHandler<UpdateOverrideRecordCommand, OverrideRecordDto>
{
    private static readonly string[] SearchSuffixes = ["_Code", "_Name", "_Number", "_Login_Name", "_Title", "_Email", "_Subject", "_Phone"];
    private const string Mask = "••••••";

    public async Task<Result<IReadOnlyList<OverrideTableDto>>> Handle(ListOverrideTablesQuery query, CancellationToken cancellationToken)
    {
        if ((await access.RequireAsync(OverrideLevel.Read, cancellationToken)) is { IsFailure: true } denied) return denied.Error;
        var result = new List<OverrideTableDto>();
        foreach (var (_, table) in All()) result.Add(await DescribeAsync(table, cancellationToken));
        return result.OrderBy(t => t.Module).ThenBy(t => t.Table).ToList();
    }

    public async Task<Result<IReadOnlyList<OverrideRowDto>>> Handle(SearchOverrideRecordsQuery query, CancellationToken cancellationToken)
    {
        var found = await OpenAsync(query.Table, OverrideLevel.Read, cancellationToken);
        if (found.IsFailure) return found.Error;
        var (source, table, dto) = found.Value;
        var fields = await FieldsAsync(table, dto, cancellationToken);
        var searchable = SearchColumns(table, fields);
        var status = StatusColumn(table);
        var rows = await source.SearchAsync(table.Key, query.Search, searchable, 50, cancellationToken);
        return rows.Select(r => new OverrideRowDto(r.Id,
                string.Join(" – ", searchable.Take(2).Select(c => r.Values.GetValueOrDefault(c)).Where(v => !string.IsNullOrEmpty(v))),
                status is null ? null : r.Values.GetValueOrDefault(status)))
            .ToList();
    }

    public async Task<Result<OverrideRecordDto>> Handle(GetOverrideRecordQuery query, CancellationToken cancellationToken)
    {
        var found = await OpenAsync(query.Table, OverrideLevel.Read, cancellationToken);
        if (found.IsFailure) return found.Error;
        var (source, table, dto) = found.Value;
        var record = await source.GetAsync(table.Key, query.Id, cancellationToken);
        if (record is null) return CommonErrors.NotFound(table.Table);
        await source.RecordAsync(table.Key, record.Id, "Admin_Override.Read", new { level = 1, reason = query.Reason.Trim() }, cancellationToken);
        return await ToDtoAsync(table, dto, record, cancellationToken);
    }

    public async Task<Result<OverrideRecordDto>> Handle(UpdateOverrideRecordCommand command, CancellationToken cancellationToken)
    {
        var found = await OpenAsync(command.Table, OverrideLevel.Edit, cancellationToken);
        if (found.IsFailure) return found.Error;
        var (source, table, dto) = found.Value;
        if (table.ReadOnlyReason is { } readOnly) return Error.BusinessRule("OVERRIDE_TABLE_READ_ONLY", readOnly);

        var record = await source.GetAsync(table.Key, command.Id, cancellationToken);
        if (record is null) return CommonErrors.NotFound(table.Table);
        if (await access.SelfProtectionAsync(table, record, cancellationToken) is { } self) return OverrideErrors.SelfProtected(self);

        var fields = await FieldsAsync(table, dto, cancellationToken);
        var changes = new List<object>();
        foreach (var (column, value) in command.Changes)
        {
            var field = fields.FirstOrDefault(f => string.Equals(f.Column, column, StringComparison.OrdinalIgnoreCase));
            if (field is null || !field.Editable)
                return Error.Validation("OVERRIDE_FIELD_NOT_EDITABLE", Texts.F("Cột {0} không sửa được bằng công cụ (trường hệ thống, ẩn hoặc nhạy cảm).", column),
                    new Dictionary<string, string[]> { [column] = ["Không sửa được."] });
            // Khóa ngoại: bản ghi được tham chiếu phải tồn tại trong công ty (BR-DATA-01) – kể cả bảng của phân hệ khác.
            if (field.Reference is { } reference && Guid.TryParse(value, out var target) && !await ReferenceExistsAsync(reference, target, cancellationToken))
                return CommonErrors.ReferenceNotFound(reference, column);
            changes.Add(new { column = field.Column, before = record.Values.GetValueOrDefault(field.Column), after = value });
        }

        var applied = await source.ApplyAsync(table.Key, command.Id, command.RowVersion, command.Changes, "Admin_Override.Edit",
            new { level = 3, reason = command.Reason.Trim(), changes }, cancellationToken);
        if (applied.IsFailure) return applied.Error;
        return await ToDtoAsync(table, dto, applied.Value, cancellationToken);
    }

    // ---------- dùng chung ----------

    private IEnumerable<(IDataCorrectionSource Source, CorrectionTable Table)> All() =>
        sources.SelectMany(s => s.Tables.Select(t => (s, t)));

    private async Task<Result<(IDataCorrectionSource Source, CorrectionTable Table, OverrideTableDto Dto)>> OpenAsync(string key, OverrideLevel level,
        CancellationToken cancellationToken)
    {
        if ((await access.RequireAsync(level, cancellationToken)) is { IsFailure: true } denied) return denied.Error;
        var hit = All().FirstOrDefault(x => string.Equals(x.Table.Key, key?.Trim(), StringComparison.OrdinalIgnoreCase));
        if (hit.Table is null) return CommonErrors.NotFound("Bảng");
        var dto = await DescribeAsync(hit.Table, cancellationToken);
        if (!dto.Accessible) return OverrideErrors.TablePermission(dto.RequiredPermission!);
        return (hit.Source, hit.Table, dto);
    }

    private async Task<OverrideTableDto> DescribeAsync(CorrectionTable table, CancellationToken cancellationToken)
    {
        var catalog = ModelCatalog.Find(table.Schema, table.Table);
        // Quyền nhạy cảm khai báo riêng (lương, hồ sơ hạn chế…) trước; còn lại quyền đọc của thực thể (chốt bảo mật 2026-12-06: mọi bảng phải có quyền).
        var permission = CorrectionPolicy.TablePermission(table.Schema, table.Table)
            ?? CorrectionPolicy.DerivedTablePermission(catalog?.Module ?? table.Schema, table.Table, KnownCodes(), table.Key);
        var accessible = permission is not null && await access.HasAsync(permission, cancellationToken);
        return new OverrideTableDto(table.Key, table.Schema, table.Table, catalog?.Module ?? table.Schema, catalog?.Purpose is { } purpose ? Texts.T(purpose) : table.Table, // đa ngôn ngữ: mô tả theo người xem
            table.ReadOnlyReason is { } reason ? Texts.T(reason) : null, permission, accessible);
    }

    private IReadOnlySet<string>? _knownCodes;

    private IReadOnlySet<string> KnownCodes() =>
        _knownCodes ??= permissionProviders.SelectMany(p => p.GetDefinitions()).Select(d => d.Code).ToHashSet(StringComparer.Ordinal);

    private async Task<List<OverrideFieldDto>> FieldsAsync(CorrectionTable table, OverrideTableDto dto, CancellationToken cancellationToken)
    {
        var catalog = ModelCatalog.Find(table.Schema, table.Table);
        var result = new List<OverrideFieldDto>();
        foreach (var f in table.Fields)
        {
            var info = catalog?.Fields.GetValueOrDefault(f.Column);
            var masked = info?.SensitivePermission is { } p && !await access.HasAsync(p, cancellationToken);
            result.Add(new OverrideFieldDto(f.Column, info?.Meaning is { } meaning ? Texts.T(meaning) : f.Column, f.Kind, f.Nullable, f.MaxLength, f.Options, info?.Reference,
                Editable: !f.System && !masked && dto.ReadOnlyReason is null && !CorrectionPolicy.IsProtectedColumn(f), masked));
        }
        return result;
    }

    private static List<string> SearchColumns(CorrectionTable table, List<OverrideFieldDto> fields) =>
        fields.Where(f => f.Kind == CorrectionKinds.Text && !f.Masked && SearchSuffixes.Any(s => f.Column.EndsWith(s, StringComparison.OrdinalIgnoreCase)))
            .Select(f => f.Column).Take(4).ToList();

    private static string? StatusColumn(CorrectionTable table) =>
        table.Fields.FirstOrDefault(f => f.Kind == CorrectionKinds.Enum && f.Column.EndsWith("_Status", StringComparison.OrdinalIgnoreCase))?.Column;

    private async Task<OverrideRecordDto> ToDtoAsync(CorrectionTable table, OverrideTableDto dto, CorrectionRecord record, CancellationToken cancellationToken)
    {
        var fields = await FieldsAsync(table, dto, cancellationToken);
        var values = fields.ToDictionary(f => f.Column, f => f.Masked && record.Values.GetValueOrDefault(f.Column) is not null
            ? Mask : record.Values.GetValueOrDefault(f.Column), StringComparer.OrdinalIgnoreCase);
        var protectedReason = table.ReadOnlyReason
                              ?? (await access.LevelAsync(cancellationToken) < OverrideLevel.Edit ? Texts.T("Cần mức 3 để sửa.") : null)
                              ?? await access.SelfProtectionAsync(table, record, cancellationToken);
        return new OverrideRecordDto(dto, record.Id, record.RowVersion ?? string.Empty, fields, values, protectedReason is null ? null : Texts.T(protectedReason));
    }

    private async Task<bool> ReferenceExistsAsync(string reference, Guid id, CancellationToken cancellationToken)
    {
        foreach (var (source, table) in All().Where(x => string.Equals(x.Table.Table, reference, StringComparison.OrdinalIgnoreCase)))
            if (await source.ExistsAsync(table.Key, id, cancellationToken)) return true;
        return false;
    }
}
