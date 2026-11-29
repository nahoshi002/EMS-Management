using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.HumanResource.Contracts;
using Ems.SharedKernel.Results;

namespace Ems.Modules.HumanResource.Application.Personnel;

/// <summary>
/// Tên hiển thị của các tài khoản ("Mã NV – Họ tên", tài khoản không gắn nhân viên thì tên đăng nhập) để màn hình nghiệp vụ hiện tên
/// người phụ trách/người duyệt thay vì mã (lỗi UI 2026-11-22: người dùng không có IAM.User.Read chỉ thấy mã). Chỉ cần đăng nhập: chỉ trả
/// họ tên – thông tin mà người dùng đã thấy trên chính bản ghi nghiệp vụ – không lộ hồ sơ, lương hay trạng thái tài khoản; trong công ty
/// hiện tại (bộ lọc Company_ID); tối đa <see cref="MaxIds"/> mã mỗi lần.
/// </summary>
[AllowAuthenticated]
public sealed record ListPersonNamesQuery(IReadOnlyList<Guid> Ids) : IQuery<IReadOnlyList<PersonNameDto>>
{
    public const int MaxIds = 100; // 100 GUID ≈ 4 KB URL, dưới giới hạn dòng yêu cầu 8 KB của Kestrel
}

/// <summary>
/// Tìm người để giao việc (ô chủ sở hữu/người phụ trách/ủy quyền) khi không có IAM.User.Read – ui-gaps 2026-11-22: trước đây phải nhập ID.
/// Chỉ tài khoản nội bộ đang hoạt động; tìm theo mã/họ tên nhân viên hoặc tên đăng nhập; từ <see cref="MinLength"/> ký tự; tối đa
/// <see cref="MaxResults"/> kết quả; chỉ trả mã tài khoản + họ tên như /Person_Name.
/// </summary>
[AllowAuthenticated]
public sealed record SearchPersonNamesQuery(string? Search) : IQuery<IReadOnlyList<PersonNameDto>>
{
    public const int MinLength = 2;
    public const int MaxResults = 20;
}

internal sealed class PersonNameHandlers(PeopleDirectory people) :
    IQueryHandler<ListPersonNamesQuery, IReadOnlyList<PersonNameDto>>,
    IQueryHandler<SearchPersonNamesQuery, IReadOnlyList<PersonNameDto>>
{
    public async Task<Result<IReadOnlyList<PersonNameDto>>> Handle(SearchPersonNamesQuery query, CancellationToken cancellationToken)
    {
        var search = query.Search?.Trim() ?? "";
        if (search.Length < SearchPersonNamesQuery.MinLength) return Array.Empty<PersonNameDto>();
        var found = await people.SearchAsync(search, SearchPersonNamesQuery.MaxResults, cancellationToken);
        return found.Select(p => new PersonNameDto(p.Key, p.Value)).OrderBy(p => p.Name, StringComparer.CurrentCulture).ToList();
    }

    public async Task<Result<IReadOnlyList<PersonNameDto>>> Handle(ListPersonNamesQuery query, CancellationToken cancellationToken)
    {
        var ids = query.Ids.Where(id => id != Guid.Empty).Distinct().ToList();
        if (ids.Count > ListPersonNamesQuery.MaxIds)
            return Error.Validation("ids", Texts.F("Tối đa {0} tài khoản mỗi lần.", ListPersonNamesQuery.MaxIds));
        var names = await people.NamesAsync(ids, cancellationToken);
        return names.Select(n => new PersonNameDto(n.Key, n.Value)).ToList();
    }
}
