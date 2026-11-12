namespace Ems.Modules.Organization.Contracts;

/// <summary>
/// Cổng công khai của ORG cho phân hệ khác (docs/architecture/overview.md "Ranh giới phân hệ").
/// Khi tách ORG thành dịch vụ riêng, chỉ cần cài lại interface này bằng HTTP client.
/// </summary>
public interface IOrganizationModuleApi
{
    /// <summary>Phòng ban đã thành lập (không còn là phương án chờ duyệt) tồn tại trong công ty của phiên hiện tại.</summary>
    Task<bool> DepartmentExistsAsync(Guid departmentId, CancellationToken cancellationToken = default);

    /// <summary>Vị trí có tồn tại trong công ty của phiên hiện tại không.</summary>
    Task<bool> PositionExistsAsync(Guid positionId, CancellationToken cancellationToken = default);

    /// <summary>Nhân viên phụ trách đơn vị (Department_Manager_Employee_ID) – SYS dùng làm người duyệt "quản lý đơn vị".</summary>
    Task<Guid?> GetDepartmentManagerEmployeeIdAsync(Guid departmentId, CancellationToken cancellationToken = default);

    /// <summary>Mã, tên đơn vị cho báo cáo của phân hệ khác (dữ liệu ORG xem toàn công ty).</summary>
    Task<IReadOnlyDictionary<Guid, DepartmentInfo>> GetDepartmentsAsync(IReadOnlyCollection<Guid> departmentIds,
        CancellationToken cancellationToken = default);

    /// <summary>Tìm công ty đang hoạt động theo mã (dùng khi đăng nhập, chưa có phiên).</summary>
    Task<Guid?> FindActiveCompanyIdAsync(string companyCode, CancellationToken cancellationToken = default);

    /// <summary>Mã, tên, đơn vị của các vị trí (vd PAY tra bậc lương theo mã vị trí – dữ liệu ORG xem toàn công ty).</summary>
    Task<IReadOnlyDictionary<Guid, PositionInfo>> GetPositionsAsync(IReadOnlyCollection<Guid> positionIds, CancellationToken cancellationToken = default);

    /// <summary>Các công ty đang hoạt động – tác vụ định kỳ của Worker chạy lần lượt theo từng công ty (chưa có phiên).</summary>
    Task<IReadOnlyList<Guid>> GetActiveCompanyIdsAsync(CancellationToken cancellationToken = default);
}

public sealed record DepartmentInfo(Guid Id, string Code, string Name);

public sealed record PositionInfo(Guid Id, string Code, string Name, Guid DepartmentId);
