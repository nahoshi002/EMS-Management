using System.Security.Cryptography;
using System.Text;
using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Exports;
using Ems.BuildingBlocks.Application.Files;
using Ems.BuildingBlocks.Application.Imports;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Platform.Contracts;
using Ems.Modules.Platform.Domain;
using Ems.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Ems.Modules.Platform.Application.Imports;

// FR-SYS-006 Nhập xuất dữ liệu: mẫu nhập, kiểm tra trước ghi, báo lỗi từng dòng, nạp lại không sinh bản ghi trùng.
// Quy trình: (1) tải tệp lên → kiểm tra, chưa ghi (Validated) → (2) xác nhận, gửi lại đúng tệp → ghi dòng hợp lệ (Completed).

/// <summary>Giới hạn tiếp nhận tệp nhập – giả định kỹ thuật, chỉnh trong cấu hình "Imports".</summary>
public sealed class ImportOptions
{
    public const string SectionName = "Imports";

    public long MaxFileSizeBytes { get; set; } = 5L * 1024 * 1024;
    public int MaxRows { get; set; } = 10_000;
}

/// <summary>Đọc tệp CSV nhập: UTF-8, dòng tiêu đề khớp mẫu, giới hạn dung lượng và số dòng.</summary>
internal sealed class ImportFileReader(IOptions<ImportOptions> options, ISpreadsheetReader spreadsheets)
{
    /// <param name="IsXlsx">Tệp xlsx theo mẫu (quyết định 2026-11-23) – tệp lỗi trả cùng định dạng.</param>
    public sealed record ParsedFile(string Sha256, IReadOnlyList<ImportRow> Rows, IReadOnlyList<string> Header, bool IsXlsx = false);

    public async Task<Result<ParsedFile>> ReadAsync(Stream content, IImportHandler handler, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, cancellationToken);
        if (buffer.Length == 0) return PlatformErrors.ImportFileInvalid(Texts.T("Tệp rỗng."));
        if (buffer.Length > settings.MaxFileSizeBytes)
            return PlatformErrors.ImportFileInvalid(Texts.F("Tệp vượt dung lượng cho phép ({0} MB).", settings.MaxFileSizeBytes / 1024 / 1024));

        var bytes = buffer.ToArray();
        // xlsx (zip: "PK") theo mẫu tải về, hoặc CSV UTF-8.
        var isXlsx = bytes.Length > 4 && bytes[0] == 0x50 && bytes[1] == 0x4B && bytes[2] == 0x03 && bytes[3] == 0x04;
        IReadOnlyList<(int Line, string[] Fields)> records;
        if (isXlsx)
        {
            try
            {
                records = spreadsheets.ReadFirstSheet(new MemoryStream(bytes, writable: false));
            }
            catch (InvalidDataException ex)
            {
                return PlatformErrors.ImportFileInvalid(ex.Message);
            }
        }
        else
        {
            string text;
            try
            {
                text = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes);
            }
            catch (DecoderFallbackException)
            {
                return PlatformErrors.ImportFileInvalid(Texts.T("Tệp phải là xlsx theo mẫu hoặc CSV mã hóa UTF-8."));
            }
            try
            {
                records = Csv.Parse(text);
            }
            catch (Csv.CsvFormatException ex)
            {
                return PlatformErrors.ImportFileInvalid(ex.Message);
            }
        }
        if (records.Count < 2) return PlatformErrors.ImportFileInvalid(Texts.T("Tệp cần dòng tiêu đề và ít nhất một dòng dữ liệu."));
        if (records.Count - 1 > settings.MaxRows) return PlatformErrors.ImportFileInvalid(Texts.F("Tệp vượt {0} dòng.", settings.MaxRows));

        var header = records[0].Fields.Select(h => h.Trim()).ToArray();
        var known = handler.Columns.Select(c => c.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var unknown = header.Where(h => !known.Contains(h)).ToList();
        if (unknown.Count > 0) return PlatformErrors.ImportFileInvalid(Texts.F("Cột không có trong mẫu: {0}.", string.Join(", ", unknown)));
        var duplicated = header.GroupBy(h => h, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        if (duplicated.Count > 0) return PlatformErrors.ImportFileInvalid(Texts.F("Cột lặp: {0}.", string.Join(", ", duplicated)));
        var missing = handler.Columns.Where(c => c.Required && !header.Contains(c.Name, StringComparer.OrdinalIgnoreCase)).Select(c => c.Name).ToList();
        if (missing.Count > 0) return PlatformErrors.ImportFileInvalid(Texts.F("Thiếu cột bắt buộc: {0}.", string.Join(", ", missing)));

        // Chuẩn hóa tên cột theo mẫu để bộ nhập tra cứu không phân biệt hoa thường.
        var canonical = header.Select(h => handler.Columns.First(c => c.Name.Equals(h, StringComparison.OrdinalIgnoreCase)).Name).ToArray();
        var rows = records.Skip(1).Select(r => new ImportRow(r.Line,
            canonical.Select((name, i) => (name, value: i < r.Fields.Length ? r.Fields[i] : null))
                .ToDictionary(x => x.name, x => x.value))).ToList();

        return new ParsedFile(Convert.ToHexStringLower(SHA256.HashData(bytes)), rows, canonical, isXlsx);
    }

    /// <summary>Tệp lỗi: các dòng lỗi giữ nguyên giá trị gốc + số dòng + mô tả lỗi.</summary>
    public static byte[] ErrorFile(IReadOnlyList<string> header, IReadOnlyList<ImportRow> rows, IReadOnlyList<ImportRowResult> results,
        ITabularDocumentWriter? xlsxWriter = null)
    {
        var errors = results.Where(r => !r.IsValid).ToDictionary(r => r.LineNumber);
        if (xlsxWriter is not null)
        {
            // Nguồn xlsx → tệp lỗi xlsx: sửa ngay trên tệp lỗi rồi nhập lại phần đã sửa.
            var table = new ExportTable(header.Prepend("Dòng").Append("Lỗi").ToList(),
                rows.Where(r => errors.ContainsKey(r.LineNumber)).Select(r => (IReadOnlyList<string?>)header.Select(h => r.Values.GetValueOrDefault(h))
                    .Prepend(r.LineNumber.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append(string.Join("; ", errors[r.LineNumber].Errors)).ToList()).ToList());
            return xlsxWriter.Write(new TabularDocument("Lỗi nhập dữ liệu", ["Cột \"Dòng\" là số dòng trong tệp đã tải lên; cột \"Lỗi\" mô tả lỗi."],
                [new DocumentSection("Lỗi", table)]), ExportFormat.Xlsx);
        }
        var lines = new List<IEnumerable<string?>> { header.Prepend("Dong").Append("Loi") };
        lines.AddRange(rows.Where(r => errors.ContainsKey(r.LineNumber)).Select(r =>
            header.Select(h => r.Values.GetValueOrDefault(h)).Prepend(r.LineNumber.ToString())
                .Append(string.Join("; ", errors[r.LineNumber].Errors))));
        return Csv.Write(lines);
    }
}

[RequirePermission(PlatformPermissions.Import.Read)]
public sealed record ListImportTypesQuery : IQuery<IReadOnlyList<ImportTypeDto>>;

/// <summary>Mẫu nhập: CSV (UTF-8 có BOM, chỉ dòng tiêu đề) hoặc xlsx (tiêu đề + ghi chú cột + trang "Hướng dẫn" – quyết định 2026-11-23).</summary>
[RequirePermission(PlatformPermissions.Import.Read)]
public sealed record GetImportTemplateQuery(string Type, ExportFormat Format = ExportFormat.Csv) : IQuery<byte[]>;

/// <summary>Tệp lỗi của lô: CSV hoặc xlsx (cùng định dạng tệp đã nhập).</summary>
public sealed record ImportErrorFile(Stream Content, bool IsXlsx);

[RequirePermission(PlatformPermissions.Import.Read)]
/// <summary>Type: đúng loại; Search: loại dữ liệu chứa từ khóa.</summary>
public sealed record ListImportBatchesQuery(PageRequest Page, string? Type, ImportBatchStatus? Status, string? Search = null) : IQuery<PagedResult<ImportBatchDto>>;

[RequirePermission(PlatformPermissions.Import.Read)]
public sealed record GetImportBatchQuery(Guid Id) : IQuery<ImportBatchDto>;

/// <summary>Tệp lỗi từng dòng của lô (FR-SYS-006 "Báo lỗi từng dòng").</summary>
[RequirePermission(PlatformPermissions.Import.Read)]
public sealed record DownloadImportErrorsQuery(Guid Id) : IQuery<ImportErrorFile>;

/// <summary>Bước 1: tải tệp lên và kiểm tra trước ghi. Không ghi dữ liệu nghiệp vụ.</summary>
[RequirePermission(PlatformPermissions.Import.Create)]
public sealed record ValidateImportCommand(string Type, Stream Content) : ICommand<ImportBatchResultDto>;

/// <summary>Bước 2: xác nhận, gửi lại đúng tệp đã kiểm tra (so khớp Import_Batch_Source_Hash), ghi các dòng hợp lệ.</summary>
[RequirePermission(PlatformPermissions.Import.Create)]
public sealed record CommitImportCommand(Guid Id, byte[] RowVersion, Stream Content) : ICommand<ImportBatchResultDto>;

[RequirePermission(PlatformPermissions.Import.Create)]
public sealed record CancelImportCommand(Guid Id, byte[] RowVersion) : ICommand<ImportBatchResultDto>;

internal sealed class ValidateImportValidator : AbstractValidator<ValidateImportCommand>
{
    public ValidateImportValidator() => RuleFor(x => x.Type).NotEmpty().MaximumLength(100);
}

/// <summary>Phạm vi lô nhập: Company – mọi lô; còn lại – lô do chính mình tạo.</summary>
internal sealed class ImportAccess(IPlatformDbContext db, IPermissionService permissions, ICurrentUser currentUser)
{
    public async Task<IQueryable<ImportBatch>> VisibleAsync(string permissionCode, CancellationToken cancellationToken)
    {
        var scopes = await permissions.GetScopesAsync(permissionCode, cancellationToken);
        if (scopes.HasCompany()) return db.ImportBatches;
        var me = currentUser.UserId;
        return db.ImportBatches.Where(b => b.CreatedByUserId == me);
    }
}

internal sealed class ImportHandlers(
    IPlatformDbContext db,
    ICurrentUser currentUser,
    IPermissionService permissions,
    IFileStore files,
    ImportFileReader reader,
    ImportAccess access,
    ISpreadsheetReader spreadsheets,
    ITabularDocumentWriter writer,
    IEnumerable<IImportHandler> handlers) :
    IQueryHandler<ListImportTypesQuery, IReadOnlyList<ImportTypeDto>>,
    IQueryHandler<GetImportTemplateQuery, byte[]>,
    IQueryHandler<ListImportBatchesQuery, PagedResult<ImportBatchDto>>,
    IQueryHandler<GetImportBatchQuery, ImportBatchDto>,
    IQueryHandler<DownloadImportErrorsQuery, ImportErrorFile>,
    ICommandHandler<ValidateImportCommand, ImportBatchResultDto>,
    ICommandHandler<CommitImportCommand, ImportBatchResultDto>,
    ICommandHandler<CancelImportCommand, ImportBatchResultDto>
{
    private static readonly SortMap<ImportBatch> Sort = new SortMap<ImportBatch>()
        .Add("createdAt", b => b.CreatedAt).Add("type", b => b.Type).Add("status", b => b.Status).Default("-createdAt");

    public Task<Result<IReadOnlyList<ImportTypeDto>>> Handle(ListImportTypesQuery query, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Success<IReadOnlyList<ImportTypeDto>>(handlers.OrderBy(h => h.ImportType)
            .Select(h => new ImportTypeDto(h.ImportType, h.RequiredPermission,
                h.Columns.Select(c => new ImportColumnDto(c.Name, c.Required, c.Description)).ToList()))
            .ToList()));

    public Task<Result<byte[]>> Handle(GetImportTemplateQuery query, CancellationToken cancellationToken)
    {
        var handler = Find(query.Type);
        return Task.FromResult(handler is null
            ? Result.Failure<byte[]>(PlatformErrors.ImportTypeNotSupported(query.Type))
            : Result.Success(query.Format == ExportFormat.Xlsx
                ? spreadsheets.Template($"Mẫu nhập {handler.ImportType}", handler.Columns.Select(c => (c.Name, c.Required, (string?)c.Description)).ToList())
                : Csv.Write([handler.Columns.Select(c => c.Name)])));
    }

    public async Task<Result<PagedResult<ImportBatchDto>>> Handle(ListImportBatchesQuery query, CancellationToken cancellationToken) =>
        await (await access.VisibleAsync(PlatformPermissions.Import.Read, cancellationToken)).AsNoTracking()
            .WhereIf(!string.IsNullOrWhiteSpace(query.Type), b => b.Type == query.Type)
            .WhereIf(!string.IsNullOrWhiteSpace(query.Search), b => b.Type.Contains(query.Search!.Trim()))
            .WhereIf(query.Status.HasValue, b => b.Status == query.Status)
            .ToPageAsync(query.Page, Sort, ImportBatchMappings.Projection, cancellationToken);

    public async Task<Result<ImportBatchDto>> Handle(GetImportBatchQuery query, CancellationToken cancellationToken)
    {
        var batch = await (await access.VisibleAsync(PlatformPermissions.Import.Read, cancellationToken)).AsNoTracking()
            .Where(b => b.Id == query.Id).Select(ImportBatchMappings.Projection).FirstOrDefaultAsync(cancellationToken);
        return batch is null ? CommonErrors.NotFound(nameof(ImportBatch)) : batch;
    }

    public async Task<Result<ImportErrorFile>> Handle(DownloadImportErrorsQuery query, CancellationToken cancellationToken)
    {
        var batch = await (await access.VisibleAsync(PlatformPermissions.Import.Read, cancellationToken)).AsNoTracking()
            .FirstOrDefaultAsync(b => b.Id == query.Id, cancellationToken);
        if (batch is null) return CommonErrors.NotFound(nameof(ImportBatch));
        if (batch.ErrorFileKey is null) return PlatformErrors.ImportErrorFileMissing;
        // Tệp lỗi chứa dòng gốc (vd số định danh nhân viên): cần cả quyền nghiệp vụ của loại nhập như khi kiểm tra/ghi (BR-IAM-02 – ADMIN không đọc thay).
        if (Find(batch.Type) is not { } handler || !await permissions.HasPermissionAsync(handler.RequiredPermission, cancellationToken))
            return CommonErrors.Forbidden;

        // FR-SYS-007: xuất tệp được ghi nhật ký. Tệp lỗi chứa dữ liệu gốc của người nhập.
        db.RecordAccess("Import_Batch", batch.Id, "Download_Error_File");
        await db.SaveChangesAsync(cancellationToken);
        await using var stream = await files.OpenReadAsync(batch.ErrorFileKey, cancellationToken);
        if (stream is null) return PlatformErrors.ImportErrorFileMissing;
        var copy = new MemoryStream();
        await stream.CopyToAsync(copy, cancellationToken);
        copy.Position = 0;
        var head = copy.GetBuffer();
        return new ImportErrorFile(copy, copy.Length > 4 && head[0] == 0x50 && head[1] == 0x4B && head[2] == 0x03 && head[3] == 0x04);
    }

    public async Task<Result<ImportBatchResultDto>> Handle(ValidateImportCommand command, CancellationToken cancellationToken)
    {
        var handler = Find(command.Type.Trim());
        if (handler is null) return PlatformErrors.ImportTypeNotSupported(command.Type);
        // Nhập không đi tắt quyền nghiệp vụ: phải có quyền tạo của phân hệ sở hữu dữ liệu.
        if (!await permissions.HasPermissionAsync(handler.RequiredPermission, cancellationToken)) return CommonErrors.Forbidden;

        var parsed = await reader.ReadAsync(command.Content, handler, cancellationToken);
        if (parsed.IsFailure) return parsed.Error;

        var existing = await db.ImportBatches.AsNoTracking()
            .Where(b => b.Type == handler.ImportType && b.SourceHash == parsed.Value.Sha256 && b.Status != ImportBatchStatus.Cancelled)
            .Select(b => (Guid?)b.Id).FirstOrDefaultAsync(cancellationToken);
        if (existing is not null) return PlatformErrors.ImportBatchDuplicate(existing.Value);

        var results = await handler.ValidateAsync(parsed.Value.Rows, cancellationToken);
        var errorKey = await StoreErrorsAsync(parsed.Value, results, cancellationToken);

        var batch = ImportBatch.CreateValidated(currentUser.CompanyId, handler.ImportType, parsed.Value.Sha256, parsed.Value.Rows.Count, errorKey);
        db.ImportBatches.Add(batch);
        await db.SaveChangesAsync(cancellationToken);
        return ToResult(batch, results, errorKey);
    }

    public async Task<Result<ImportBatchResultDto>> Handle(CommitImportCommand command, CancellationToken cancellationToken)
    {
        var batch = await (await access.VisibleAsync(PlatformPermissions.Import.Create, cancellationToken))
            .FirstOrDefaultAsync(b => b.Id == command.Id, cancellationToken);
        if (batch is null) return CommonErrors.NotFound(nameof(ImportBatch));
        var version = db.CheckAndTrackVersion(batch, command.RowVersion);
        if (version.IsFailure) return version.Error;

        var handler = Find(batch.Type);
        if (handler is null) return PlatformErrors.ImportTypeNotSupported(batch.Type);
        if (!await permissions.HasPermissionAsync(handler.RequiredPermission, cancellationToken)) return CommonErrors.Forbidden;

        var parsed = await reader.ReadAsync(command.Content, handler, cancellationToken);
        if (parsed.IsFailure) return parsed.Error;
        if (parsed.Value.Sha256 != batch.SourceHash) return PlatformErrors.ImportFileMismatch;

        // Giành lô trước khi ghi: hai lần xác nhận song song → một bên nhận 412 (Row_Version).
        batch.StartImport();
        await db.SaveChangesAsync(cancellationToken);

        // Ghi trong transaction của phân hệ sở hữu dữ liệu; dòng đã tồn tại báo trùng, không tạo bản ghi thứ hai.
        // Nếu lưu trạng thái lô bên dưới thất bại, xác nhận lại lô (Importing) vẫn an toàn vì lý do trên.
        var results = await handler.ImportAsync(parsed.Value.Rows, cancellationToken);
        var errorKey = await StoreErrorsAsync(parsed.Value, results, cancellationToken);

        batch.Complete(results.Count(r => r.IsValid), errorKey);
        await db.SaveChangesAsync(cancellationToken);
        return ToResult(batch, results, errorKey);
    }

    public async Task<Result<ImportBatchResultDto>> Handle(CancelImportCommand command, CancellationToken cancellationToken)
    {
        var batch = await (await access.VisibleAsync(PlatformPermissions.Import.Create, cancellationToken))
            .FirstOrDefaultAsync(b => b.Id == command.Id, cancellationToken);
        if (batch is null) return CommonErrors.NotFound(nameof(ImportBatch));
        var version = db.CheckAndTrackVersion(batch, command.RowVersion);
        if (version.IsFailure) return version.Error;

        batch.Cancel();
        await db.SaveChangesAsync(cancellationToken);
        return ToResult(batch, [], batch.ErrorFileKey);
    }

    private IImportHandler? Find(string type) => handlers.FirstOrDefault(h => h.ImportType == type);

    private async Task<string?> StoreErrorsAsync(ImportFileReader.ParsedFile file, IReadOnlyList<ImportRowResult> results,
        CancellationToken cancellationToken)
    {
        if (results.All(r => r.IsValid)) return null;
        using var errors = new MemoryStream(ImportFileReader.ErrorFile(file.Header, file.Rows, results, file.IsXlsx ? writer : null));
        return (await files.PutAsync(currentUser.CompanyId, errors, cancellationToken)).StorageKey;
    }

    private static ImportBatchResultDto ToResult(ImportBatch batch, IReadOnlyList<ImportRowResult> results, string? errorKey) => new(
        batch.ToDto(),
        results.Count(r => r.IsValid),
        results.Count(r => !r.IsValid),
        errorKey is not null,
        results.Where(r => !r.IsValid).Take(100).Select(r => new ImportRowErrorDto(r.LineNumber, r.Errors)).ToList());
}
