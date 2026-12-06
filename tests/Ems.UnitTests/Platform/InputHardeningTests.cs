using System.IO.Compression;
using Ems.BuildingBlocks.Application.Imports;
using Ems.BuildingBlocks.Infrastructure.Documents;
using Ems.Modules.Communication.Infrastructure.Sending;
using Ems.Modules.Platform.Application.Definitions;
using Ems.Modules.TimeAttendance.Application.Shifts;
using Ems.UnitTests.Support;

namespace Ems.UnitTests.Platform;

/// <summary>
/// Chốt bảo mật 2026-12-06 (danh sách ca kiểm thử đã duyệt): giới hạn dữ liệu đầu vào, chặn công thức trong CSV, webhook Zalo chống phát lại,
/// chặn bom nén xlsx, người duyệt trong quy trình phải tồn tại và thuộc công ty ngay khi lưu bản nháp.
/// </summary>
public sealed class InputHardeningTests : IDisposable
{
    private readonly TestApp _app = new();

    public void Dispose() => _app.Dispose();

    [Fact]
    public async Task Lists_above_the_limit_are_rejected_before_anything_runs()
    {
        var shift = Guid.NewGuid();
        var day = new DateOnly(2026, 12, 1);
        var tooMany = Enumerable.Range(0, 501).Select(_ => Guid.NewGuid()).ToList();
        var result = await _app.Send(new AssignShiftsCommand(tooMany, shift, day, day));
        Assert.Equal("VALIDATION_FAILED", result.Error.Code);
        Assert.Contains("EmployeeIds", result.Error.FieldErrors!.Keys, StringComparer.OrdinalIgnoreCase);

        // 200 nhân viên × 366 ngày > 50.000 lượt → chia nhỏ.
        var many = Enumerable.Range(0, 200).Select(_ => Guid.NewGuid()).ToList();
        var big = await _app.Send(new AssignShiftsCommand(many, shift, day, day.AddDays(365)));
        Assert.Equal("VALIDATION_FAILED", big.Error.Code);
    }

    [Fact]
    public async Task Workflow_definition_is_capped_and_approvers_are_checked_when_the_draft_is_saved()
    {
        var definition = (await _app.Send(new CreateWorkflowDefinitionCommand("QT-HD", "Thử giới hạn", "Document"))).Value;
        var steps = string.Join(",", Enumerable.Range(1, 51).Select(i => $$"""{ "code": "B{{i}}", "order": {{i}}, "approver": { "type": "Role", "roleCode": "X" } }"""));
        var tooLong = await _app.Send(new CreateWorkflowVersionCommand(definition.Id, $$"""{ "steps": [ {{steps}} ] }""", _app.Clock.Now));
        Assert.Equal("VALIDATION_FAILED", tooLong.Error.Code);

        // Tài khoản không tồn tại trong công ty → báo ngay khi lưu nháp (trước đây chỉ khi kích hoạt).
        var foreign = await _app.Send(new CreateWorkflowVersionCommand(definition.Id,
            $$"""{ "steps": [ { "code": "CAP_1", "order": 1, "approver": { "type": "Users", "userIds": ["{{Guid.NewGuid()}}"] } } ] }""", _app.Clock.Now));
        Assert.Equal("WORKFLOW_DEFINITION_INVALID", foreign.Error.Code);
    }

    [Theory]
    [InlineData("=HYPERLINK(\"http://x\",\"bấm\")", "'=HYPERLINK(\"http://x\",\"bấm\")")]
    [InlineData("+cmd|' /C calc'!A0", "'+cmd|' /C calc'!A0")]
    [InlineData("@SUM(A1)", "'@SUM(A1)")]
    [InlineData("-2+3", "'-2+3")]
    [InlineData("-5000", "-5000")]
    [InlineData("+84912345678", "+84912345678")]
    [InlineData("Nguyễn Văn A", "Nguyễn Văn A")]
    [InlineData("", "")]
    public void Csv_cells_that_excel_would_run_as_formulas_are_neutralized(string value, string expected) =>
        Assert.Equal(expected, Csv.NeutralizeFormula(value));

    [Fact]
    public void Zalo_events_older_than_five_minutes_are_not_fresh()
    {
        var now = new DateTimeOffset(2026, 12, 6, 8, 0, 0, TimeSpan.Zero);
        var ms = now.ToUnixTimeMilliseconds();
        Assert.True(ZaloWebhookEndpoint.IsFresh(ms.ToString(), now));
        Assert.True(ZaloWebhookEndpoint.IsFresh((ms - 4 * 60_000).ToString(), now));
        Assert.False(ZaloWebhookEndpoint.IsFresh((ms - 6 * 60_000).ToString(), now));
        Assert.False(ZaloWebhookEndpoint.IsFresh((ms + 6 * 60_000).ToString(), now));
        Assert.False(ZaloWebhookEndpoint.IsFresh("", now));
        Assert.False(ZaloWebhookEndpoint.IsFresh("-1", now));
        Assert.False(ZaloWebhookEndpoint.IsFresh("abc", now));
    }

    [Fact]
    public void Xlsx_zip_bombs_are_rejected_before_parsing_but_normal_files_pass()
    {
        // Một phần nén từ 60 MB số 0 (tỉ lệ nén rất cao, tổng giải nén > 50 MB).
        var bomb = new MemoryStream();
        using (var zip = new ZipArchive(bomb, ZipArchiveMode.Create, leaveOpen: true))
        using (var entry = zip.CreateEntry("xl/sharedStrings.xml", CompressionLevel.SmallestSize).Open())
        {
            var block = new byte[1024 * 1024];
            for (var i = 0; i < 60; i++) entry.Write(block);
        }
        bomb.Position = 0;
        var error = Assert.Throws<InvalidDataException>(() => ClosedXmlSpreadsheetReader.EnsureNotZipBomb(bomb));
        Assert.DoesNotContain("End of Central Directory", error.Message);
        Assert.Equal(0, bomb.Position); // vị trí đọc trả về đầu tệp

        Assert.Throws<InvalidDataException>(() => ClosedXmlSpreadsheetReader.EnsureNotZipBomb(new MemoryStream("không phải zip"u8.ToArray())));

        using var workbook = new ClosedXML.Excel.XLWorkbook();
        workbook.AddWorksheet("Mau").Cell(1, 1).Value = "Employee_Code";
        var normal = new MemoryStream();
        workbook.SaveAs(normal);
        normal.Position = 0;
        ClosedXmlSpreadsheetReader.EnsureNotZipBomb(normal); // không ném
        Assert.Single(new ClosedXmlSpreadsheetReader().ReadFirstSheet(normal));
    }
}
