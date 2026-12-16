using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Ems.Modules.HumanResource.Domain;
using Ems.Modules.HumanResource.Infrastructure.Persistence;
using Ems.Modules.Purchase.Domain;
using Ems.Modules.Purchase.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.IntegrationTests;

/// <summary>
/// A5-1 (rà soát luồng nghiệp vụ 2026-12-11, BR-PUR-01, FR-PUR-006, WF03): hai hóa đơn cùng đơn mua đối chiếu đồng thời, mỗi hóa đơn riêng lẻ nằm trong
/// giá trị đã nhận nhưng tổng vượt → khóa theo đơn (sp_getapplock trên SQL Server thật) cho đúng một hóa đơn khớp, hóa đơn kia bị giữ (On_Hold).
/// EF InMemory không kiểm được điều này.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class InvoiceMatchConcurrencyTests(EmsApiFixture api)
{
    [IntegrationFact]
    public async Task A5_1_concurrent_matches_on_one_order_never_invoice_more_than_received()
    {
        var admin = await api.ClientAsAsync("admin");
        var companyId = (await admin.GetFromJsonAsync<JsonElement>("/api/v1/Me")).GetProperty("companyId").GetGuid();
        var run = DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture)[^8..];
        var buyer = await BuyerClientAsync(admin, companyId, $"a5{run}"); // quản trị kỹ thuật không mặc nhiên có quyền PUR

        // Đơn mua đã duyệt: 10 × 50; đã nhận đạt 2 → giá trị nhận 100. Hai hóa đơn 60 + 60 = 120 > 100 (dung sai 1% × 60 = 0,6).
        Guid first, second;
        using (var scope = api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PurchaseDbContext>();
            var partner = Partner.Create(companyId, $"A5{run}", "Nhà cung cấp A5", "Supplier", null, null);
            db.Partners.Add(partner);
            var supplier = Supplier.Create(companyId, partner.Id);
            db.Suppliers.Add(supplier);
            var order = PurchaseOrder.Create(companyId, $"DM-A5-{run}", 1, supplier.Id, null, "VND", null);
            db.PurchaseOrders.Add(order);
            var line = PurchaseOrderLine.Create(companyId, order.Id, "Giấy A4", 10, 50, Guid.NewGuid());
            db.PurchaseOrderLines.Add(line);
            order.Approve(ReceiptProgress.Partial);
            var receipt = GoodsReceipt.Post(companyId, order.Id, DateTimeOffset.UtcNow);
            db.GoodsReceipts.Add(receipt);
            db.GoodsReceiptLines.Add(GoodsReceiptLine.Create(companyId, receipt.Id, line.Id, 2, 0));
            var a = SupplierInvoice.Create(companyId, supplier.Id, order.Id, $"HD-A5-1-{run}", new DateOnly(2026, 11, 9), 60, "VND");
            var b = SupplierInvoice.Create(companyId, supplier.Id, order.Id, $"HD-A5-2-{run}", new DateOnly(2026, 11, 9), 60, "VND");
            db.SupplierInvoices.AddRange(a, b);
            await db.SaveChangesAsync();
            (first, second) = (a.Id, b.Id);
        }

        // Hai yêu cầu đối chiếu song song (đề nghị chi FIN có thể lỗi vì dòng ngân sách giả – kết quả đối chiếu đã lưu trước khi gọi FIN).
        var responses = await Task.WhenAll(new[] { first, second }.Select(id => Task.Run(() => buyer.PostAsync($"/api/v1/Supplier_Invoice/{id}/Match", null))));
        var bodies = string.Join(" | ", await Task.WhenAll(responses.Select(async r => $"{(int)r.StatusCode} {await r.Content.ReadAsStringAsync()}")));

        using (var scope = api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PurchaseDbContext>();
            var statuses = await db.SupplierInvoices.IgnoreQueryFilters().AsNoTracking().Where(i => i.Id == first || i.Id == second)
                .Select(i => new { i.Status, i.Amount }).ToListAsync();
            var invoiced = statuses.Where(s => s.Status is SupplierInvoiceStatus.Matched or SupplierInvoiceStatus.Transferred).Sum(s => s.Amount);
            Assert.True(60m == invoiced, bodies); // không vượt giá trị đã nhận (100)
            Assert.Single(statuses, s => s.Status == SupplierInvoiceStatus.On_Hold);
        }
    }

    /// <summary>Người mua hàng: nhân viên + vai trò có quyền đối chiếu hóa đơn PUR phạm vi công ty (cùng cách BankPaymentApiTests).</summary>
    private async Task<HttpClient> BuyerClientAsync(HttpClient admin, Guid companyId, string login)
    {
        Guid employeeId;
        using (var scope = api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<HumanResourceDbContext>();
            var employee = Employee.CreateMigrated(companyId, login.ToUpperInvariant(), $"Nhân viên {login}", null, null, null, null, null);
            db.Employees.Add(employee);
            await db.SaveChangesAsync();
            employeeId = employee.Id;
        }
        var permissions = await admin.GetFromJsonAsync<JsonElement>("/api/v1/Permission");
        var role = await (await admin.PostAsJsonAsync("/api/v1/Role", new { code = login.ToUpperInvariant(), name = $"Mua hàng {login}" })).Content
            .ReadFromJsonAsync<JsonElement>();
        var roleId = role.GetProperty("id").GetGuid();
        var get = await admin.GetAsync($"/api/v1/Role/{roleId}");
        var put = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/Role/{roleId}/Permissions")
        {
            Content = JsonContent.Create(new
            {
                permissions = permissions.EnumerateArray().Where(p => p.GetProperty("code").GetString() == "PUR.SupplierInvoice.Manage")
                    .Select(p => new { permissionId = p.GetProperty("id").GetGuid(), scopePolicy = "Company" }).ToList(),
            }),
        };
        put.Headers.IfMatch.Add(get.Headers.ETag!);
        Assert.Equal(HttpStatusCode.OK, (await admin.SendAsync(put)).StatusCode);
        var created = await admin.PostAsJsonAsync("/api/v1/User", new { loginName = login, type = "Employee", employeeId });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var user = await created.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(HttpStatusCode.Created,
            (await admin.PostAsJsonAsync($"/api/v1/User/{user.GetProperty("id").GetGuid()}/Roles", new { roleId, scopeType = "Company" })).StatusCode);
        return await api.ClientAsAsync(login);
    }
}
