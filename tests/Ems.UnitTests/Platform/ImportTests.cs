using System.Text;
using Ems.BuildingBlocks.Application.Imports;
using Ems.Modules.HumanResource.Application;
using Ems.Modules.Platform.Application.Imports;
using Ems.Modules.Platform.Contracts;
using Ems.SharedKernel.Results;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;

namespace Ems.UnitTests.Platform;

/// <summary>FR-SYS-006 qua pipeline thật, bộ nhập "Employee" của HR, kho tệp thật.</summary>
public sealed class ImportTests : IDisposable
{
    private readonly TestApp _app = new();

    private const string Header = "Employee_Code,Employee_Name,Employee_Birth_Date,Employee_Email,Employee_Identity_Number";

    private static Stream Csv(params string[] lines) =>
        new MemoryStream([.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(string.Join("\r\n", lines))]);

    private static readonly string[] Mixed =
    [
        Header,
        "NV01,Nguyễn Văn An,1990-05-01,an@nah.vn,",
        "NV02,\"Trần, Thị Bình\",,binh@nah.vn,",   // dấu phẩy trong ô có nháy
        ",Thiếu mã,,,",                             // lỗi: thiếu mã
        "NV04,Ngày sai,01/02/1990,,",               // lỗi: định dạng ngày
        "NV01,Lặp mã trong tệp,,,",                 // lỗi: lặp mã
        "NV06,Email sai,,khong-phai-email,",        // lỗi: email
    ];

    private Task<Result<ImportBatchResultDto>> Validate(params string[] lines) => _app.Send(new ValidateImportCommand("Employee", Csv(lines)));

    private Task<Result<ImportBatchResultDto>> Commit(ImportBatchResultDto validated, params string[] lines) =>
        _app.Send(new CommitImportCommand(validated.Batch.Id, Convert.FromBase64String(validated.Batch.RowVersion), Csv(lines)));

    private Task<int> EmployeeCount() => _app.Hr(db => db.Employees.CountAsync());

    [Fact]
    public async Task FR_SYS_006_template_lists_workbook_columns()
    {
        var types = (await _app.Send(new ListImportTypesQuery())).Value;
        var employee = Assert.Single(types, t => t.Type == "Employee");
        Assert.Equal("HR.Employee.Create", employee.RequiredPermission);

        var template = Encoding.UTF8.GetString((await _app.Send(new GetImportTemplateQuery("Employee"))).Value).TrimStart('﻿');
        Assert.StartsWith("Employee_Code,Employee_Name,", template);
    }

    [Fact]
    public async Task FR_SYS_006_validation_reports_each_row_and_writes_nothing()
    {
        var result = (await Validate(Mixed)).Value;

        Assert.Equal("Validated", result.Batch.Status);
        Assert.Equal(6, result.Batch.RowsTotal);
        Assert.Equal(0, result.Batch.RowsAccepted);
        Assert.Equal(2, result.ValidRows);
        Assert.Equal(new[] { 4, 5, 6, 7 }, result.Errors.Select(e => e.LineNumber));
        Assert.True(result.HasErrorFile);
        Assert.Equal(0, await EmployeeCount()); // kiểm tra trước ghi

        var file = (await _app.Send(new DownloadImportErrorsQuery(result.Batch.Id))).Value;
        Assert.False(file.IsXlsx); // nguồn CSV → tệp lỗi CSV
        await using var errors = file.Content;
        var text = await new StreamReader(errors, Encoding.UTF8).ReadToEndAsync();
        Assert.StartsWith("Dong,Employee_Code", text.TrimStart('﻿'));
        Assert.Contains("yyyy-MM-dd", text);
        Assert.DoesNotContain("Nguyễn Văn An", text); // chỉ dòng lỗi
    }

    [Fact]
    public async Task FR_SYS_006_commit_writes_valid_rows_and_same_file_cannot_be_loaded_again()
    {
        var validated = (await Validate(Mixed)).Value;
        var committed = await Commit(validated, Mixed);

        Assert.Equal("Completed", committed.Value.Batch.Status);
        Assert.Equal(2, committed.Value.Batch.RowsAccepted);
        Assert.Equal(2, await EmployeeCount());
        Assert.Equal("Trần, Thị Bình", await _app.Hr(db => db.Employees.Where(e => e.Code == "NV02").Select(e => e.Name).SingleAsync()));

        var again = await Validate(Mixed);
        Assert.Equal("IMPORT_BATCH_DUPLICATE", again.Error.Code);
    }

    [Fact]
    public async Task FR_SYS_006_reloading_rows_in_a_new_file_does_not_duplicate_records()
    {
        var first = (await Validate(Header, "NV01,An,,,")).Value;
        await Commit(first, Header, "NV01,An,,,");

        string[] second = [Header, "NV01,An (nạp lại),,,", "NV02,Bình,,,"];
        var result = (await Commit((await Validate(second)).Value, second)).Value;

        Assert.Equal(1, result.Batch.RowsAccepted);
        Assert.Contains("đã tồn tại", Assert.Single(result.Errors).Errors[0]);
        Assert.Equal(2, await EmployeeCount());
    }

    [Fact]
    public async Task Commit_requires_the_same_file_that_was_validated()
    {
        var validated = (await Validate(Header, "NV01,An,,,")).Value;
        var result = await Commit(validated, Header, "NV01,An,,,", "NV99,Thêm sau khi kiểm tra,,,");
        Assert.Equal("IMPORT_FILE_MISMATCH", result.Error.Code);
        Assert.Equal(0, await EmployeeCount());
    }

    [Fact]
    public async Task Batch_cannot_be_committed_twice_or_after_cancel()
    {
        var validated = (await Validate(Header, "NV01,An,,,")).Value;
        var done = (await Commit(validated, Header, "NV01,An,,,")).Value;
        var twice = await _app.Send(new CommitImportCommand(done.Batch.Id, Convert.FromBase64String(done.Batch.RowVersion), Csv(Header, "NV01,An,,,")));
        Assert.Equal("IMPORT_BATCH_INVALID_STATUS_TRANSITION", twice.Error.Code);

        var other = (await Validate(Header, "NV02,Bình,,,")).Value;
        var cancelled = (await _app.Send(new CancelImportCommand(other.Batch.Id, Convert.FromBase64String(other.Batch.RowVersion)))).Value;
        Assert.Equal("Cancelled", cancelled.Batch.Status);
        Assert.True((await Validate(Header, "NV02,Bình,,,")).IsSuccess); // lô đã hủy không chặn nạp lại
    }

    [Fact]
    public async Task FR_IAM_005_identity_number_requires_permission_even_through_import()
    {
        _app.Permissions.Denied.Add(HumanResourcePermissions.Employee.Identity);
        var result = (await Validate(Header, "NV01,An,,,001099012345")).Value;
        Assert.Contains("FR-IAM-005", Assert.Single(result.Errors).Errors[0]);
    }

    [Fact]
    public async Task Import_requires_business_permission_of_owner_module()
    {
        _app.Permissions.Denied.Add(HumanResourcePermissions.Employee.Create);
        var result = await Validate(Header, "NV01,An,,,");
        Assert.Equal(ErrorType.Forbidden, result.Error.Type);
    }

    [Theory]
    [InlineData("Ma,Ten\r\nNV01,An", "Cột không có trong mẫu")]
    [InlineData("Employee_Name\r\nAn", "Thiếu cột bắt buộc")]
    [InlineData("Employee_Code,Employee_Name", "ít nhất một dòng dữ liệu")]
    [InlineData("Employee_Code,Employee_Name\r\n\"NV01,An", "nháy đóng")]
    public async Task File_level_errors_are_rejected(string content, string message)
    {
        var result = await _app.Send(new ValidateImportCommand("Employee", new MemoryStream(Encoding.UTF8.GetBytes(content))));
        Assert.Equal("IMPORT_FILE_INVALID", result.Error.Code);
        Assert.Contains(message, result.Error.Message);
    }

    [Fact]
    public async Task Non_utf8_file_is_rejected_and_unknown_type_is_rejected()
    {
        var latin = await _app.Send(new ValidateImportCommand("Employee", new MemoryStream([0x45, 0x6D, 0xE9, 0x0A, 0xFF])));
        Assert.Equal("IMPORT_FILE_INVALID", latin.Error.Code);
        Assert.Equal("IMPORT_TYPE_NOT_SUPPORTED", (await _app.Send(new ValidateImportCommand("Purchase_Order", Csv(Header)))).Error.Code);
    }

    [Fact]
    public void Csv_parser_handles_quotes_newlines_and_bom()
    {
        var records = Ems.BuildingBlocks.Application.Imports.Csv.Parse("﻿a,b\r\n\"x \"\"y\"\"\",\"dòng 1\ndòng 2\"\r\n\r\nz,\r\n");
        Assert.Equal(3, records.Count);
        Assert.Equal(new[] { "x \"y\"", "dòng 1\ndòng 2" }, records[1].Fields);
        Assert.Equal(2, records[1].Line);
        Assert.Equal(5, records[2].Line);
        Assert.Equal(new[] { "z", "" }, records[2].Fields);
    }

    public void Dispose() => _app.Dispose();
}
