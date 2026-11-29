namespace Ems.SharedKernel.Domain;

/// <summary>Bản ghi thuộc một công ty (có <c>Company_ID</c>); DbContext áp bộ lọc toàn cục theo công ty của phiên.</summary>
public interface ICompanyScoped
{
    Guid CompanyId { get; }
}

/// <summary>Đánh dấu thực thể chính là công ty (Company): dùng Id làm phạm vi công ty khi ghi nhật ký.</summary>
public interface ICompanyRoot
{
    Guid Id { get; }
}

/// <summary>Có <c>*_Created_At</c>, <c>*_Created_By_User_ID</c>.</summary>
public interface ICreationAudited
{
    void MarkCreated(DateTimeOffset at, Guid? userId);
}

/// <summary>Có đủ 4 trường dấu vết Created/Updated.</summary>
public interface IAuditable : ICreationAudited
{
    void MarkUpdated(DateTimeOffset at, Guid? userId);
}

/// <summary>Có <c>*_Row_Version</c>; API nhận If-Match, xung đột trả 412.</summary>
public interface IHasRowVersion
{
    byte[] RowVersion { get; }
}

/// <summary>Bảng chỉ thêm (AGENTS.md quy tắc 10): không sửa, không xóa.</summary>
public interface IAppendOnly;

/// <summary>
/// Ngoại lệ có chủ đích cho quy tắc "không xóa cứng": chỉ dùng cho bảng liên kết cấu hình
/// (vd Role_Permission) và thông báo đã đọc quá hạn giữ (Notification, chốt 2026-11-23) – việc xóa vẫn được ghi Audit_Log với giá trị trước.
/// </summary>
public interface IHardDeletable;
