namespace Ems.Modules.HumanResource.Contracts;

/// <summary>Nơi công tác chính của nhân viên tại một ngày (FR-HR-004).</summary>
public sealed record EmployeePlacement(Guid EmployeeId, Guid DepartmentId, Guid PositionId, DateOnly EffectiveFrom, DateOnly? EffectiveTo)
{
    /// <summary>Hiệu lực tại ngày <paramref name="day"/> – khoảng [từ, đến) (D16).</summary>
    public bool Covers(DateOnly day) => EffectiveFrom <= day && (EffectiveTo == null || EffectiveTo > day);
}

/// <summary>Tra phân công chính theo (nhân viên, ngày) trên danh sách đã nạp một lần (thay cho mỗi ngày một truy vấn).</summary>
public sealed class PlacementTimeline(IEnumerable<EmployeePlacement> placements)
{
    private readonly ILookup<Guid, EmployeePlacement> _byEmployee = placements.ToLookup(p => p.EmployeeId);

    public EmployeePlacement? At(Guid employeeId, DateOnly day) => _byEmployee[employeeId].FirstOrDefault(p => p.Covers(day));
}

/// <summary>Cổng công khai của HR cho phân hệ khác (ORG kiểm tra người phụ trách, IAM kiểm tra tài khoản nhân viên…).</summary>
public interface IHumanResourceModuleApi
{
    /// <summary>Nhân viên có tồn tại trong công ty của phiên hiện tại (kiểm tra tham chiếu, không theo phạm vi hồ sơ).</summary>
    Task<bool> EmployeeExistsAsync(Guid employeeId, CancellationToken cancellationToken = default);

    /// <summary>Số CCCD trên hồ sơ nhân viên (null nếu chưa có) – chỉ để đối chiếu người ký số là chính chủ (chốt bảo mật 2026-12-06), không trả ra API khác.</summary>
    Task<string?> GetIdentityNumberAsync(Guid employeeId, CancellationToken cancellationToken = default);

    /// <summary>Các mã trong <paramref name="employeeIds"/> là hồ sơ nhân viên có thật (một truy vấn).</summary>
    Task<IReadOnlySet<Guid>> GetExistingEmployeeIdsAsync(IReadOnlyCollection<Guid> employeeIds, CancellationToken cancellationToken = default);

    Task<EmployeePlacement?> GetPrimaryPlacementAsync(Guid employeeId, DateOnly on, CancellationToken cancellationToken = default);

    /// <summary>Như <see cref="GetPrimaryPlacementAsync"/> cho nhiều nhân viên trong một truy vấn (không có phân công chính thì vắng mặt).</summary>
    Task<IReadOnlyDictionary<Guid, EmployeePlacement>> GetPrimaryPlacementsAsync(IReadOnlyCollection<Guid> employeeIds, DateOnly on,
        CancellationToken cancellationToken = default);

    /// <summary>Như <see cref="GetPrimaryEmployeeIdsAsync(Guid, DateOnly, CancellationToken)"/> cho nhiều đơn vị trong một truy vấn.</summary>
    Task<IReadOnlyList<Guid>> GetPrimaryEmployeeIdsAsync(IReadOnlyCollection<Guid> departmentIds, DateOnly on, CancellationToken cancellationToken = default);

    /// <summary>Mọi phân công chính của các nhân viên có hiệu lực giao với [<paramref name="from"/>, <paramref name="to"/>] – dùng với <see cref="PlacementTimeline"/>.</summary>
    Task<PlacementTimeline> GetPrimaryPlacementTimelineAsync(IReadOnlyCollection<Guid> employeeIds, DateOnly from, DateOnly to,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Tài khoản đang hoạt động của nhân viên đang làm việc có phân công chính ở các đơn vị (phạm vi quyền "Đơn vị" theo người phụ trách hồ sơ).
    /// Hai truy vấn bất kể số người (trước đây mỗi nhân viên một truy vấn).
    /// </summary>
    Task<IReadOnlySet<Guid>> GetDepartmentUserIdsAsync(IReadOnlyCollection<Guid> departmentIds, DateOnly on, CancellationToken cancellationToken = default);

    /// <summary>
    /// Số người theo đơn vị/vị trí tại ngày (FR-ORG-004, FR-ORG-008) – chỉ hồ sơ đã phát hành (Active) mà người gọi được xem
    /// theo HR.Employee.Read (FR-SYS-008, FR-IAM-004). Null khi người gọi không có quyền xem nhân sự.
    /// <paramref name="departmentIds"/> giới hạn vào các đơn vị (null = mọi đơn vị); tổng số người đếm trên đúng tập đó.
    /// </summary>
    Task<HeadcountSnapshot?> GetHeadcountAsync(DateOnly on, IReadOnlyCollection<Guid>? departmentIds = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Thông tin liên hệ cơ bản để gửi thông báo (EML FR-EML-003/004): mã, họ tên, email, trạng thái, đơn vị công tác chính tại ngày.
    /// Không gồm trường nhạy cảm. Nhân viên không có trong công ty bị bỏ qua.
    /// </summary>
    Task<IReadOnlyList<EmployeeContact>> GetEmployeeContactsAsync(IReadOnlyCollection<Guid> employeeIds, DateOnly on,
        CancellationToken cancellationToken = default);

    /// <summary>Tài khoản nhận lương đang dùng (Active) tại thời điểm gọi – bước 7 (2026-12-06). Nhân viên chưa có tài khoản không có trong kết quả.</summary>
    Task<IReadOnlyDictionary<Guid, EmployeeSalaryAccount>> GetSalaryAccountsAsync(IReadOnlyCollection<Guid> employeeIds,
        CancellationToken cancellationToken = default);

    /// <summary>Nhân viên đang hoạt động có phân công chính tại đơn vị vào ngày <paramref name="on"/> (chốt danh sách theo đơn vị – FR-EML-004).</summary>
    Task<IReadOnlyList<Guid>> GetPrimaryEmployeeIdsAsync(Guid departmentId, DateOnly on, CancellationToken cancellationToken = default);

    /// <summary>
    /// C4 (chốt 2026-12-12): số nhân viên chưa ngừng (nháp hoặc đang làm) còn phân công (chính hoặc kiêm nhiệm) tại đơn vị từ ngày <paramref name="on"/> trở
    /// đi – kể cả phân công bắt đầu sau ngày đó. Dùng chặn ngừng đơn vị còn nhân sự.
    /// </summary>
    Task<int> CountAssignedEmployeesAsync(Guid departmentId, DateOnly on, CancellationToken cancellationToken = default);

    /// <summary>
    /// Nhân viên đang làm việc có phân công hiệu lực ngày <paramref name="on"/> (chính hoặc kiêm nhiệm) ở đơn vị <paramref name="departmentId"/>
    /// vào một trong các chức danh <paramref name="positionIds"/> – tìm trưởng/phó đơn vị theo chức danh (chốt 2026-11-28).
    /// </summary>
    Task<IReadOnlyList<Guid>> GetEmployeesInPositionsAsync(Guid departmentId, IReadOnlyCollection<Guid> positionIds, DateOnly on,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Nhân viên có mã hoặc họ tên chứa <paramref name="search"/> (tối đa <paramref name="take"/>) – để danh sách ở phân hệ khác (chấm công, đề nghị tài
    /// chính) tìm theo người (ô tìm kiếm, ui-gaps 2026-11-22). Chỉ trả mã nhân viên; danh sách gọi vẫn giới hạn theo phạm vi quyền của mình.
    /// </summary>
    Task<IReadOnlyList<Guid>> FindEmployeeIdsAsync(string search, int take = 500, CancellationToken cancellationToken = default);

    /// <summary>
    /// Tra cứu gọn cho người tạo tài khoản (chủ dự án chốt 2026-12-10): CHỈ mã + họ tên của nhân viên chưa nghỉ (Draft/Active) trong công ty của phiên,
    /// mã hoặc tên chứa <paramref name="search"/>, tối đa <paramref name="take"/>. Không trả lương, liên hệ, hồ sơ hạn chế (AC12). KHÔNG kiểm tra quyền –
    /// phân hệ gọi chịu trách nhiệm (IAM kiểm IAM.User.Create).
    /// </summary>
    Task<IReadOnlyList<EmployeeNameOption>> SearchEmployeeNamesAsync(string search, int take = 20, CancellationToken cancellationToken = default);

    /// <summary>Mã nhân viên → Employee_ID (không phân biệt hoa thường) trong công ty của phiên – nhận dữ liệu từ máy/tệp (FR-TIME-002).</summary>
    Task<IReadOnlyDictionary<string, Guid>> FindEmployeeIdsByCodesAsync(IReadOnlyCollection<string> codes, CancellationToken cancellationToken = default);

    /// <summary>
    /// Tên hiển thị "mã – tên nhân viên" của các tài khoản (tài khoản không gắn nhân viên: tên đăng nhập) kèm nhân viên gắn – để phân hệ khác hiển thị
    /// người phụ trách mà không cần IAM.User.Read (chốt 2026-11-13: chọn người theo nhân viên).
    /// </summary>
    Task<IReadOnlyDictionary<Guid, PersonName>> GetUserDisplayNamesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// Quyết định nghỉ việc ĐÃ DUYỆT (loại có cờ Termination) của các nhân viên – sớm nhất theo ngày hiệu lực. TRN dùng để xác định vi phạm cam kết
    /// đào tạo (FR-TRN-006 – chốt 2026-11-13). Không theo phạm vi quyền người gọi (tác vụ hệ thống).
    /// </summary>
    Task<IReadOnlyDictionary<Guid, EmployeeTermination>> GetTerminationsAsync(IReadOnlyCollection<Guid> employeeIds, CancellationToken cancellationToken = default);
}

/// <summary>Mã + họ tên nhân viên – tra cứu tối thiểu, không kèm dữ liệu nhân sự khác.</summary>
public sealed record EmployeeNameOption(Guid EmployeeId, string Code, string Name);

public sealed record EmployeeContact(Guid EmployeeId, string Code, string Name, string? Email, string Status, Guid? PrimaryDepartmentId);

/// <summary>Người kiêm nhiệm được đếm riêng để không cộng trùng (FR-ORG-008).</summary>
public sealed record DepartmentHeadcount(Guid DepartmentId, int PrimaryPeople, int ConcurrentPeople);

/// <summary>Số người đang giữ một vị trí (chính hoặc kiêm nhiệm) – so với định biên (FR-ORG-004).</summary>
public sealed record PositionHeadcount(Guid DepartmentId, Guid PositionId, int Holders);

/// <summary>
/// <paramref name="DistinctPeople"/> = số người (mỗi người một lần); <paramref name="PrimaryAssignments"/> và
/// <paramref name="ConcurrentAssignments"/> = số vị trí đang được giữ – trình bày riêng (FR-ORG-008).
/// </summary>
public sealed record HeadcountSnapshot(
    DateOnly On, IReadOnlyList<DepartmentHeadcount> Departments, IReadOnlyList<PositionHeadcount> Positions,
    int DistinctPeople, int PrimaryAssignments, int ConcurrentAssignments);

// Thân yêu cầu HTTP.

public sealed record SaveEmployeeRequest(
    string Code, string Name, DateOnly? BirthDate, string? Email, string? Phone, string? IdentityNumber, DateOnly? HireDate);

public sealed record CreateAssignmentRequest(Guid PositionId, Guid DepartmentId, bool IsPrimary, DateOnly EffectiveFrom, DateOnly? EffectiveTo);

public sealed record EndAssignmentRequest(DateOnly EffectiveTo);

public sealed record SubmitBankAccountRequest(string BankCode, string AccountNumber, string HolderName, string? Reason);

/// <summary>Tài khoản nhận lương đang dùng của nhân viên (đủ số – chỉ cho phân hệ Lương lập tệp/lệnh chi, không trả thẳng ra API).</summary>
public sealed record EmployeeSalaryAccount(Guid EmployeeId, string BankCode, string AccountNumber, string HolderName);

/// <summary>Tên hiển thị của một tài khoản và nhân viên gắn (nếu có).</summary>
public sealed record PersonName(Guid UserId, string Name, Guid? EmployeeId);

/// <summary>Quyết định nghỉ việc đã duyệt: mã quyết định, số, ngày hiệu lực.</summary>
public sealed record EmployeeTermination(Guid EmployeeId, Guid DecisionId, string Number, DateOnly EffectiveDate);
