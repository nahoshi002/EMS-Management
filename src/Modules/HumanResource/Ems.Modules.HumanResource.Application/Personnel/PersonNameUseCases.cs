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

internal sealed class PersonNameHandlers(PeopleDirectory people) : IQueryHandler<ListPersonNamesQuery, IReadOnlyList<PersonNameDto>>
{
    public async Task<Result<IReadOnlyList<PersonNameDto>>> Handle(ListPersonNamesQuery query, CancellationToken cancellationToken)
    {
        var ids = query.Ids.Where(id => id != Guid.Empty).Distinct().ToList();
        if (ids.Count > ListPersonNamesQuery.MaxIds)
            return Error.Validation("ids", $"Tối đa {ListPersonNamesQuery.MaxIds} tài khoản mỗi lần.");
        var names = await people.NamesAsync(ids, cancellationToken);
        return names.Select(n => new PersonNameDto(n.Key, n.Value)).ToList();
    }
}
