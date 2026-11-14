using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.Organization.Contracts;
using Ems.Modules.Security.Contracts;
using Ems.SharedKernel.Time;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.Modules.Documents.Application;

/// <summary>
/// Người và đơn vị cho DOC (chốt 2026-11-14): nhân viên / đơn vị chính hôm nay của người gọi, tài khoản của nhân viên hoặc của đơn vị (người có phân công chính),
/// tên hiển thị. Lấy dịch vụ HR/IAM/ORG khi cần (tránh vòng phụ thuộc lúc khởi tạo: HR cũng gọi DOC).
/// </summary>
internal sealed class DocumentPeople(ICurrentUser currentUser, IServiceProvider services, TimeProvider clock)
{
    private (Guid? Employee, Guid? Department)? _me;

    private IHumanResourceModuleApi Hr => services.GetRequiredService<IHumanResourceModuleApi>();
    private ISecurityModuleApi Security => services.GetRequiredService<ISecurityModuleApi>();

    public DateOnly Today => clock.GetLocalToday();

    public async Task<(Guid? Employee, Guid? Department)> MeAsync(CancellationToken cancellationToken)
    {
        if (_me is { } cached) return cached;
        var employee = await Security.GetLinkedEmployeeIdAsync(currentUser.UserId, cancellationToken);
        Guid? department = employee is { } e ? (await Hr.GetPrimaryPlacementAsync(e, Today, cancellationToken))?.DepartmentId : null;
        _me = (employee, department);
        return _me.Value;
    }

    /// <summary>Tài khoản đang hoạt động của các nhân viên và của người có phân công chính tại các đơn vị (hôm nay).</summary>
    public async Task<IReadOnlyList<Guid>> UsersAsync(IEnumerable<Guid> employeeIds, IEnumerable<Guid> departmentIds, CancellationToken cancellationToken)
    {
        var employees = employeeIds.ToHashSet();
        foreach (var department in departmentIds.Distinct())
            employees.UnionWith(await Hr.GetPrimaryEmployeeIdsAsync(department, Today, cancellationToken));
        var users = new List<Guid>();
        foreach (var employee in employees)
            if (await Security.FindActiveUserIdByEmployeeAsync(employee, cancellationToken) is { } user) users.Add(user);
        return users.Distinct().ToList();
    }

    public async Task<IReadOnlyList<Guid>> EmployeesOfDepartmentAsync(Guid departmentId, CancellationToken cancellationToken) =>
        await Hr.GetPrimaryEmployeeIdsAsync(departmentId, Today, cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, string>> DepartmentNamesAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        ids.Count == 0 ? new Dictionary<Guid, string>()
            : (await services.GetRequiredService<IOrganizationModuleApi>().GetDepartmentsAsync(ids, cancellationToken))
            .ToDictionary(d => d.Key, d => $"{d.Value.Code} – {d.Value.Name}");

    public async Task<IReadOnlyDictionary<Guid, string>> EmployeeNamesAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        ids.Count == 0 ? new Dictionary<Guid, string>()
            : (await Hr.GetEmployeeContactsAsync(ids, Today, cancellationToken)).ToDictionary(e => e.EmployeeId, e => $"{e.Code} – {e.Name}");

    public async Task<IReadOnlyDictionary<Guid, string>> UserNamesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
        userIds.Count == 0 ? new Dictionary<Guid, string>()
            : (await Hr.GetUserDisplayNamesAsync(userIds, cancellationToken)).ToDictionary(x => x.Key, x => x.Value.Name);

    public async Task<bool> DepartmentExistsAsync(Guid id, CancellationToken cancellationToken) =>
        await services.GetRequiredService<IOrganizationModuleApi>().DepartmentExistsAsync(id, cancellationToken);

    public async Task<bool> EmployeeExistsAsync(Guid id, CancellationToken cancellationToken) => await Hr.EmployeeExistsAsync(id, cancellationToken);
}
