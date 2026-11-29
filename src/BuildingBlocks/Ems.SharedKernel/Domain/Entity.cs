namespace Ems.SharedKernel.Domain;

/// <summary>Gốc của mọi entity: khóa Guid do EF Core sinh tuần tự (ADR-0003), danh sách sự kiện miền.</summary>
public abstract class Entity
{
    private readonly List<DomainEvent> _domainEvents = [];

    public Guid Id { get; protected set; }

    public IReadOnlyCollection<DomainEvent> GetDomainEvents() => _domainEvents.AsReadOnly();

    public void ClearDomainEvents() => _domainEvents.Clear();

    protected void Raise(DomainEvent domainEvent) => _domainEvents.Add(domainEvent);
}

/// <summary>Entity có 5 trường dấu vết dùng chung: Created_At/By, Updated_At/By, Row_Version.</summary>
public abstract class AuditableEntity : Entity, IAuditable, IHasRowVersion
{
    public DateTimeOffset CreatedAt { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTimeOffset? UpdatedAt { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    /// <summary>
    /// Phiên bản hồ sơ chụp khi trình duyệt (BR-WF-01): Row_Version + thời điểm sửa cuối. Dùng chung cho mọi bộ cung cấp hồ sơ quy trình
    /// (trước đây mỗi phân hệ tự viết lại cùng một công thức – gộp 2026-11-29).
    /// </summary>
    public string WorkflowVersion() => $"{Convert.ToBase64String(RowVersion)}|{(UpdatedAt ?? CreatedAt).UtcTicks}";

    void ICreationAudited.MarkCreated(DateTimeOffset at, Guid? userId)
    {
        CreatedAt = at;
        CreatedByUserId = userId;
    }

    void IAuditable.MarkUpdated(DateTimeOffset at, Guid? userId)
    {
        UpdatedAt = at;
        UpdatedByUserId = userId;
    }
}

/// <summary>Entity nghiệp vụ thuộc một công ty (mọi entity trừ Company).</summary>
public abstract class CompanyEntity : AuditableEntity, ICompanyScoped
{
    public Guid CompanyId { get; protected set; }
}

/// <summary>Entity của bảng chỉ thêm: chỉ có Created_At/By, không Row_Version, không sửa/xóa.</summary>
public abstract class AppendOnlyEntity : Entity, ICompanyScoped, ICreationAudited, IAppendOnly
{
    public Guid CompanyId { get; protected set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public Guid? CreatedByUserId { get; private set; }

    void ICreationAudited.MarkCreated(DateTimeOffset at, Guid? userId)
    {
        CreatedAt = at;
        CreatedByUserId = userId;
    }
}
