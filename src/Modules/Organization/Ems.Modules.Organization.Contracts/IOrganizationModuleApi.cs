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

    /// <summary>
    /// Người phụ trách theo từng cấp của một đơn vị (duyệt theo cấp – chốt 2026-11-28). Chỉ tính đơn vị/chi nhánh đang hoạt động.
    /// </summary>
    Task<ManagerChain> GetManagerChainAsync(Guid departmentId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Chuỗi đơn vị để tìm lãnh đạo theo chức danh (chốt 2026-11-28): đơn vị, các đơn vị cha đang hoạt động (gần → xa), gốc, người phụ trách
    /// (Manager_Employee_ID) của từng đơn vị và trưởng chi nhánh. Đơn vị không có → null.
    /// </summary>
    Task<DepartmentChain?> GetDepartmentChainAsync(Guid departmentId, CancellationToken cancellationToken = default);

    /// <summary>Chức danh có vai trò lãnh đạo (Head/Deputy) và đơn vị của chức danh.</summary>
    Task<IReadOnlyList<LeadershipPosition>> GetLeadershipPositionsAsync(CancellationToken cancellationToken = default);
}

/// <param name="Managers">Người phụ trách (Manager_Employee_ID) của các đơn vị trong chuỗi đang hoạt động; dùng khi đơn vị chưa có ai giữ chức danh Trưởng.</param>
public sealed record DepartmentChain(Guid Unit, IReadOnlyList<Guid> Ancestors, Guid Root, IReadOnlyDictionary<Guid, Guid?> Managers, Guid? BranchManager);

/// <param name="Role">Head hoặc Deputy.</param>
public sealed record LeadershipPosition(Guid PositionId, Guid DepartmentId, string Role);

/// <param name="Unit">Trưởng chính đơn vị đó.</param>
/// <param name="Parent">Trưởng của đơn vị cha gần nhất CÓ người phụ trách (cha trống thì đi tiếp lên trên).</param>
/// <param name="Top">Trưởng của đơn vị gốc trên cây (đơn vị không có cha); gốc chưa có người phụ trách → null.</param>
/// <param name="Branch">Trưởng chi nhánh của đơn vị (đơn vị không gắn chi nhánh thì lấy chi nhánh của đơn vị cha gần nhất có gắn).</param>
public sealed record ManagerChain(Guid? Unit, Guid? Parent, Guid? Top, Guid? Branch);

public sealed record DepartmentInfo(Guid Id, string Code, string Name);

public sealed record PositionInfo(Guid Id, string Code, string Name, Guid DepartmentId);
