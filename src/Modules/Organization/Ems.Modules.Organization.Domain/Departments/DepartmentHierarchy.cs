using Ems.SharedKernel.Domain;

namespace Ems.Modules.Organization.Domain.Departments;

/// <summary>Quy tắc thuần cho cây phòng ban (BR-ORG-01; AC11 "Không vòng lặp và phân công hợp lệ").</summary>
public static class DepartmentHierarchy
{
    /// <summary>
    /// Đi ngược từ cấp trên mới lên gốc; nếu gặp lại chính phòng ban thì thay đổi tạo vòng lặp.
    /// Ném <see cref="DomainException"/> với ORG_DEPARTMENT_SELF_PARENT hoặc ORG_DEPARTMENT_CYCLE.
    /// </summary>
    public static void EnsureNoCycle(Guid departmentId, Guid? newParentId, IReadOnlyDictionary<Guid, Guid?> parentOf)
    {
        if (newParentId is null) return;
        if (newParentId == departmentId) throw new DomainException(OrganizationErrors.DepartmentSelfParent);

        var visited = new HashSet<Guid>();
        var current = newParentId;
        while (current is { } id)
        {
            if (id == departmentId || !visited.Add(id)) throw new DomainException(OrganizationErrors.DepartmentCycle);
            current = parentOf.TryGetValue(id, out var parent) ? parent : null;
        }
    }
}
