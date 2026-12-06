using Ems.BuildingBlocks.Application.Validation;
using FluentValidation;
using Ems.Modules.Purchase.Application.Orders;
using Ems.Modules.Purchase.Application.Requests;

namespace Ems.Modules.Purchase.Application;

// Chốt bảo mật 2026-12-06 (rà soát kiểm tra đầu vào): giới hạn kích thước dữ liệu gửi lên – một lệnh không được giữ transaction / bộ nhớ vô hạn.
// Mức giới hạn đặt rộng hơn nhu cầu nghiệp vụ thực tế của bệnh viện; vượt thì báo lỗi theo trường (400), không ghi gì.

internal sealed class CreatePurchaseOrderLimitsValidator : AbstractValidator<CreatePurchaseOrderCommand>
{
    public CreatePurchaseOrderLimitsValidator()
    {
        RuleFor(x => x.Lines).MaxItems(1_000);
    }
}

internal sealed class CreatePurchaseRequestLimitsValidator : AbstractValidator<CreatePurchaseRequestCommand>
{
    public CreatePurchaseRequestLimitsValidator()
    {
        RuleFor(x => x.Lines).MaxItems(1_000);
    }
}

internal sealed class PostGoodsReceiptLimitsValidator : AbstractValidator<PostGoodsReceiptCommand>
{
    public PostGoodsReceiptLimitsValidator()
    {
        RuleFor(x => x.Lines).MaxItems(1_000);
    }
}
