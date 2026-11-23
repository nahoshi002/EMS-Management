namespace Ems.BuildingBlocks.Application.Persistence;

/// <summary>
/// Đoạn chạy độc quyền theo <c>resource</c> giữa mọi bản API/Worker, KHÔNG mở transaction (khóa theo phiên kết nối). Dùng khi bên trong phải gọi hệ thống
/// ngoài (AGENTS.md quy tắc 8: không gọi hệ thống ngoài trong transaction) – vd làm mới token Zalo OA: refresh token chỉ dùng một lần nên hai tiến trình
/// không được làm mới cùng lúc. Các lần SaveChanges bên trong tự commit như bình thường.
/// </summary>
public interface IExclusiveSection
{
    Task<T> RunAsync<T>(IUnitOfWork db, string resource, Func<Task<T>> body, CancellationToken cancellationToken);
}
