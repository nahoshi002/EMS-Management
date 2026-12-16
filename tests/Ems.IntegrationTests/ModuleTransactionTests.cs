using Ems.BuildingBlocks.Application.Persistence;
using Ems.Modules.Documents.Domain;
using Ems.Modules.Documents.Infrastructure.Persistence;
using Ems.Modules.Training.Domain;
using Ems.Modules.Training.Infrastructure.Persistence;
using Ems.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.IntegrationTests;

/// <summary>
/// B2/B3 (rà soát 2026-12-11, SQ00): giao dịch dùng chung giữa DbContext của hai phân hệ trên SQL Server thật – trình duyệt (hồ sơ + quy trình SYS) và
/// TRN → CER cùng thành công hoặc cùng hoàn tác. EF InMemory không có giao dịch nên không kiểm được điều này.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class ModuleTransactionTests(EmsApiFixture api)
{
    private static string Code(string prefix) => $"{prefix}-{Guid.NewGuid():N}"[..30];

    private async Task<(bool Document, bool Course)> ExistsAsync(string documentCode, string courseCode)
    {
        using var scope = api.Services.CreateScope();
        var documents = scope.ServiceProvider.GetRequiredService<DocumentsDbContext>();
        var training = scope.ServiceProvider.GetRequiredService<TrainingDbContext>();
        return (await documents.Documents.IgnoreQueryFilters().AnyAsync(d => d.Code == documentCode),
            await training.TrainingCourses.IgnoreQueryFilters().AnyAsync(c => c.Code == courseCode));
    }

    private async Task<Result<int>> RunAsync(string documentCode, string courseCode, Func<Result<int>> outcome)
    {
        using var scope = api.Services.CreateScope();
        var documents = scope.ServiceProvider.GetRequiredService<DocumentsDbContext>();
        var training = scope.ServiceProvider.GetRequiredService<TrainingDbContext>();
        var transaction = scope.ServiceProvider.GetRequiredService<IModuleTransaction>();
        var company = Guid.NewGuid();
        documents.Documents.Add(Document.Create(company, documentCode, "Kiểm tra giao dịch", "Quy_Trinh", "Noi_Bo"));
        return await transaction.SaveAndRunAsync(documents, async () =>
        {
            await transaction.EnlistAsync(training, CancellationToken.None); // như WorkflowModuleApi / CredentialModuleApi
            var start = DateTimeOffset.UtcNow.AddDays(10);
            training.TrainingCourses.Add(TrainingCourse.Create(company, courseCode, "Lớp kiểm tra", start, start.AddHours(4), null));
            await training.SaveChangesAsync();
            return outcome();
        }, CancellationToken.None);
    }

    [IntegrationFact]
    public async Task Both_module_writes_commit_together()
    {
        var (document, course) = (Code("TX-OK"), Code("TX-OK"));
        Assert.True((await RunAsync(document, course, () => 1)).IsSuccess);
        Assert.Equal((true, true), await ExistsAsync(document, course));
    }

    [IntegrationFact]
    public async Task Failure_result_of_the_second_step_rolls_back_the_first_module_too()
    {
        var (document, course) = (Code("TX-FAIL"), Code("TX-FAIL"));
        var result = await RunAsync(document, course, () => Error.BusinessRule("TEST_FAIL", "Bước sau lỗi"));
        Assert.Equal("TEST_FAIL", result.Error.Code);
        Assert.Equal((false, false), await ExistsAsync(document, course)); // không còn hồ sơ "chờ duyệt" mà thiếu quy trình
    }

    [IntegrationFact]
    public async Task Exception_in_the_second_step_rolls_back_both_modules()
    {
        var (document, course) = (Code("TX-EX"), Code("TX-EX"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => RunAsync(document, course, () => throw new InvalidOperationException("mất kết nối")));
        Assert.Equal((false, false), await ExistsAsync(document, course));
    }
}
