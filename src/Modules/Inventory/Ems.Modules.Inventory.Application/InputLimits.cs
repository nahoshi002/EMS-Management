using Ems.BuildingBlocks.Application.Validation;
using FluentValidation;
using Ems.Modules.Inventory.Application.Counts;

namespace Ems.Modules.Inventory.Application;

// Chốt bảo mật 2026-12-06 (rà soát kiểm tra đầu vào): giới hạn kích thước dữ liệu gửi lên – một lệnh không được giữ transaction / bộ nhớ vô hạn.
// Mức giới hạn đặt rộng hơn nhu cầu nghiệp vụ thực tế của bệnh viện; vượt thì báo lỗi theo trường (400), không ghi gì.

internal sealed class RecordStockCountLimitsValidator : AbstractValidator<RecordStockCountCommand>
{
    public RecordStockCountLimitsValidator()
    {
        RuleFor(x => x.Lines).MaxItems(5_000); // kiểm kê cả kho thuốc có thể vài nghìn mặt hàng
    }
}
