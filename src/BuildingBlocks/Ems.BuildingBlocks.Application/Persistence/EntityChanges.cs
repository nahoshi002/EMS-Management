namespace Ems.BuildingBlocks.Application.Persistence;

/// <summary>Một thực thể vừa được lưu (thêm/sửa/xóa) – tên lớp thực thể và công ty.</summary>
public readonly record struct EntityChange(string EntityName, Guid CompanyId);

/// <summary>
/// Được gọi sau mỗi lần SaveChanges thành công của mọi phân hệ (tối ưu 2026-11-29): bộ nhớ tạm trong tiến trình (vd quyền đã giải) tự xóa khi dữ liệu nguồn
/// đổi – kể cả đổi qua công cụ vượt quyền hay nhập tệp. Phải nhanh, không ném lỗi, không gọi CSDL.
/// </summary>
public interface IEntityChangeListener
{
    void OnSaved(IReadOnlyCollection<EntityChange> changes);
}
