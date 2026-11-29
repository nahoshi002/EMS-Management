using Ems.BuildingBlocks.Application.Exports;
using Ems.BuildingBlocks.Application.Security;
using Ems.SharedKernel.Time;
using Microsoft.Extensions.Options;

namespace Ems.BuildingBlocks.Infrastructure.Documents;

/// <summary>
/// Phần đầu / khối ký văn bản (NĐ 30/2020 – quyết định 2026-11-28): cấu hình "Reports" (Cấu hình hệ thống → Văn bản báo cáo); tên cơ quan trống thì lấy tên
/// công ty (bộ tra tên "Company" của ORG); người lập = họ tên người đang xuất (bộ tra tên "User"); ngày = hôm nay giờ Việt Nam.
/// </summary>
public sealed class ReportHeaderBuilder(IOptions<ReportHeaderOptions> options, ICurrentUser currentUser, IEnumerable<IExportNameLookup> lookups, TimeProvider clock)
    : IReportHeaderBuilder
{
    public async Task<ReportHeader> BuildAsync(string documentType, string typeCode, CancellationToken cancellationToken)
    {
        var o = options.Value;
        var organization = string.IsNullOrWhiteSpace(o.OrganizationName)
            ? await NameAsync(RefKinds.Company, currentUser.CompanyId, cancellationToken) ?? ""
            : o.OrganizationName.Trim();
        var preparer = await NameAsync(RefKinds.User, currentUser.UserId, cancellationToken);
        var recipients = (o.Recipients ?? "").Split([';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        return new ReportHeader(string.IsNullOrWhiteSpace(o.ParentOrganization) ? null : o.ParentOrganization.Trim(), organization,
            string.IsNullOrWhiteSpace(o.OrganizationAbbreviation) ? null : o.OrganizationAbbreviation.Trim(),
            string.IsNullOrWhiteSpace(o.Place) ? "……" : o.Place.Trim(), clock.GetLocalToday(), documentType, typeCode, recipients,
            preparer ?? currentUser.LoginName, string.IsNullOrWhiteSpace(o.SignerAuthority) ? null : o.SignerAuthority.Trim(),
            string.IsNullOrWhiteSpace(o.SignerTitle) ? "GIÁM ĐỐC" : o.SignerTitle.Trim());
    }

    private async Task<string?> NameAsync(string kind, Guid id, CancellationToken cancellationToken)
    {
        if (id == Guid.Empty || lookups.FirstOrDefault(l => l.Kind == kind) is not { } lookup) return null;
        var names = await lookup.NamesAsync([id], cancellationToken);
        return names.TryGetValue(id, out var name) ? name : null;
    }
}
