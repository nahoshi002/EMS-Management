using Ems.SharedKernel.Results;

namespace Ems.BuildingBlocks.Application.Persistence;

/// <summary>
/// Một giao dịch SQL dùng chung cho nhiều phân hệ trong cùng một yêu cầu (SQ00, AGENTS.md quy tắc 8 – rà soát luồng 2026-12-11 B2/B3).
/// Mỗi phân hệ có DbContext riêng nhưng cùng một CSDL: phân hệ chủ mở giao dịch trên kết nối của mình, phân hệ được gọi qua cổng
/// (vd SYS khi trình duyệt, CER khi ghi chứng chỉ từ đào tạo) <see cref="EnlistAsync"/> vào cùng kết nối và giao dịch đó.
/// Thân trả lỗi (Result thất bại) hoặc ném ngoại lệ → hoàn tác TẤT CẢ, không còn hồ sơ "Chờ duyệt" thiếu quy trình hay chứng chỉ mồ côi.
/// Không gọi hệ thống ngoài bên trong (quy tắc 8). CSDL không quan hệ (kiểm thử đơn vị InMemory) → chạy thẳng, không giao dịch.
/// </summary>
public interface IModuleTransaction
{
    /// <summary>Chạy <paramref name="body"/> trong một giao dịch mở trên kết nối của <paramref name="owner"/>; lồng trong giao dịch đang chạy thì dùng lại giao dịch đó.</summary>
    Task<Result<T>> RunAsync<T>(IUnitOfWork owner, Func<Task<Result<T>>> body, CancellationToken cancellationToken);

    /// <summary>Đưa <paramref name="unit"/> vào giao dịch đang chạy của yêu cầu này; không có giao dịch nào → không làm gì.</summary>
    Task EnlistAsync(IUnitOfWork unit, CancellationToken cancellationToken);
}

public static class ModuleTransactionExtensions
{
    /// <summary>
    /// Lưu thay đổi đang chờ của <paramref name="owner"/> rồi chạy <paramref name="next"/> (vd trình SYS) – cùng một giao dịch (B2).
    /// SYS chụp phiên bản hồ sơ từ bản vừa lưu trong cùng giao dịch.
    /// </summary>
    public static Task<Result<T>> SaveAndRunAsync<T>(this IModuleTransaction transaction, IUnitOfWork owner, Func<Task<Result<T>>> next,
        CancellationToken cancellationToken) =>
        transaction.RunAsync(owner, async () =>
        {
            await owner.SaveChangesAsync(cancellationToken);
            return await next();
        }, cancellationToken);
}
