using Ems.BuildingBlocks.Application.Errors;
using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Results;

namespace Ems.BuildingBlocks.Application.Persistence;

/// <summary>
/// Đơn vị công việc của một phân hệ. Một lần <see cref="SaveChangesAsync"/> ghi dữ liệu nghiệp vụ,
/// Audit_Log và Outbox_Event trong cùng một transaction (SQ00, AGENTS.md quy tắc 8).
/// </summary>
public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>Đặt Row_Version mong đợi; nếu bản ghi đã đổi, SaveChanges trả xung đột (412).</summary>
    void SetExpectedRowVersion<TEntity>(TEntity entity, byte[] expectedRowVersion) where TEntity : class, IHasRowVersion;

    /// <summary>
    /// Khóa lạc quan trên gốc aggregate: ghi lại bản ghi (tăng Row_Version) dù không đổi trường nào, để hai giao dịch
    /// cùng kiểm tra quy tắc trên dữ liệu con (vd không chồng lấn khoảng thời gian) không thể cùng thành công –
    /// giao dịch sau nhận xung đột 412 và phải thử lại.
    /// </summary>
    void LockForUpdate<TEntity>(TEntity entity) where TEntity : class, IHasRowVersion;

    /// <summary>
    /// Ghi Audit_Log cho thao tác không đổi dữ liệu (vd tải tệp – ADR-0005, NV-03) trong lần SaveChanges kế tiếp.
    /// Gọi <see cref="SaveChangesAsync"/> TRƯỚC khi trả dữ liệu, để không có lượt truy cập nào thiếu dấu vết.
    /// </summary>
    void RecordAccess(string resourceType, Guid? resourceId, string action, object? details = null);

    /// <summary>Như trên nhưng chỉ rõ công ty và người thực hiện – cho thao tác chưa có phiên (vd đăng nhập, KT-01).</summary>
    void RecordAccess(Guid companyId, Guid? actorUserId, string resourceType, Guid? resourceId, string action, object? details = null);
}

/// <summary>Vi phạm unique index (trùng mã…), tầng Infrastructure đổi từ lỗi SQL 2601/2627.</summary>
public sealed class UniqueConstraintViolationException(string? constraintName, Exception innerException)
    : Exception($"Vi phạm ràng buộc duy nhất {constraintName}.", innerException)
{
    public string? ConstraintName { get; } = constraintName;
}

public static class RowVersionExtensions
{
    /// <summary>So Row_Version của entity với If-Match; khác nhau → 412.</summary>
    public static Result EnsureVersion(this IHasRowVersion entity, byte[] expected) =>
        entity.RowVersion.AsSpan().SequenceEqual(expected) ? Result.Success() : CommonErrors.VersionMismatch;

    /// <summary>Kiểm tra sớm và đặt Row_Version mong đợi để chặn ghi đè đồng thời.</summary>
    public static Result CheckAndTrackVersion<TEntity>(this IUnitOfWork unitOfWork, TEntity entity, byte[] expected)
        where TEntity : class, IHasRowVersion
    {
        var check = entity.EnsureVersion(expected);
        if (check.IsSuccess) unitOfWork.SetExpectedRowVersion(entity, expected);
        return check;
    }

    public static string ToVersionString(this byte[] rowVersion) => Convert.ToBase64String(rowVersion);
}
