namespace Ems.BuildingBlocks.Application.Persistence;

/// <summary>
/// Số/mã tự sinh theo ngày ({tiền tố}{số}) – phát hiện khi kiểm thử tải NFR-PERF-001 (2026-11-15): cách "đếm + 1" cho các yêu cầu đồng thời cùng một số,
/// người dùng nhận 409. Số kế tiếp lấy sau số lớn nhất, và bước "tìm số + lưu" chạy độc quyền qua <see cref="ISerialNumberLock"/>.
/// </summary>
public static class SequenceNumbers
{
    /// <summary>Số kế tiếp sau số lớn nhất trong các mã có cùng tiền tố (phần sau tiền tố không phải số thì bỏ qua).</summary>
    public static int Next(IEnumerable<string> existingCodes, string prefix) =>
        existingCodes.Select(c => c.Length > prefix.Length && int.TryParse(c[prefix.Length..], out var n) ? n : 0).DefaultIfEmpty(0).Max() + 1;
}

/// <summary>
/// Chạy một đoạn "đọc số lớn nhất → thêm bản ghi → SaveChanges" độc quyền theo <c>resource</c> (vd "DOC-CODE:{công ty}") trong một transaction CSDL,
/// để các yêu cầu đồng thời (kể cả nhiều bản API) không cấp trùng số. Đoạn <c>body</c> phải tự tạo thực thể mới mỗi lần gọi (có thể được chạy lại khi
/// kết nối lỗi tạm thời).
/// </summary>
public interface ISerialNumberLock
{
    Task<T> RunExclusiveAsync<T>(IUnitOfWork db, string resource, Func<Task<T>> body, CancellationToken cancellationToken);
}
