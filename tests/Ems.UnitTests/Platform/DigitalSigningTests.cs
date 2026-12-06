using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using Ems.BuildingBlocks.Application.Files;
using Ems.BuildingBlocks.Application.Settings;
using Ems.BuildingBlocks.Infrastructure.Documents;
using Ems.BuildingBlocks.Infrastructure.Settings;
using Ems.Modules.Documents.Application;
using Ems.Modules.Documents.Application.Documents;
using Ems.Modules.Documents.Domain;
using Ems.Modules.HumanResource.Application.Employees;
using Ems.Modules.Platform.Application.Signing;
using Ems.Modules.Platform.Contracts;
using Ems.Modules.Platform.Domain;
using Ems.Modules.Platform.Infrastructure.Signing;
using Ems.SharedKernel.Results;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace Ems.UnitTests.Platform;

/// <summary>
/// Ký số VNPT SmartCA (2026-11-28, chủ dự án – danh sách ca kiểm thử đã duyệt): ký văn bản DOC đã duyệt và báo cáo PDF; người ký nhập số định danh mỗi lần;
/// khung chữ ký hiện; văn bản giữ trạng thái quy trình, bản đã ký thành phiên bản mới. CA giả lập theo API SP769 (chữ ký RSA trên "second hash").
/// </summary>
public sealed class DigitalSigningTests : IDisposable
{
    private const string SignerId = "001099012345";
    private readonly ScriptedSmartCa _ca;
    private readonly TestApp _app;

    public DigitalSigningTests()
    {
        _app = new TestApp(configure: s =>
        {
            s.AddSingleton<ISettingsSecrets>(new Secrets());
            s.Configure<SmartCaOptions>(o =>
            {
                o.Mode = "Http";
                o.SpId = "sp-test";
                o.SpPassword = "sp-secret";
                o.PollSeconds = 1;
            });
            s.AddSingleton<ISmartCaClient>(sp => _ca!);
            s.AddScoped<SigningExecutor>();
        });
        _ca = new ScriptedSmartCa(_app.Clock);
    }

    public void Dispose() => _app.Dispose();

    /// <summary>Chốt bảo mật 2026-12-06: người ký phải là nhân viên có số CCCD = số định danh ký → tạo nhân viên + tài khoản gắn, đăng nhập bằng tài khoản đó.</summary>
    private static async Task UseSignerAsync(TestApp app, string identity = SignerId)
    {
        var suffix = Guid.NewGuid().ToString("N")[..6];
        var employee = await app.Send(new CreateEmployeeCommand("KY" + suffix, "Người ký thử", null, null, null, identity, null));
        Assert.True(employee.IsSuccess, employee.IsFailure ? employee.Error.Message : null);
        app.User.UserId = await app.Sec(async db =>
        {
            var user = Ems.Modules.Security.Domain.Users.User.Create(app.User.CompanyId, "nguoiky" + suffix, Ems.Modules.Security.Domain.UserType.Employee,
                employee.Value.Id, null);
            db.Users.Add(user);
            await db.SaveChangesAsync();
            return user.Id;
        });
    }

    [Fact]
    public async Task Signer_must_be_the_caller_with_their_own_citizen_id()
    {
        var (documentId, _) = await ReviewedDocumentAsync();
        // Tài khoản không gắn nhân viên → không ký được.
        Assert.Equal("SIGNING_SIGNER_NOT_EMPLOYEE", (await _app.Send(new StartDocumentSigningCommand(documentId, SignerId))).Error.Code);
        await UseSignerAsync(_app);
        // Số định danh của người khác → từ chối, không gửi yêu cầu tới CA, không lưu gì.
        var other = await _app.Send(new StartFileSigningCommand("bc.pdf", new MemoryStream(SamplePdf()), "079200009999", null));
        Assert.Equal(("SIGNING_SIGNER_NOT_SELF", ErrorType.Forbidden), (other.Error.Code, other.Error.Type));
        Assert.Equal(0, await _app.Sys(db => db.SigningRequests.CountAsync()));
        // Số của chính mình → gửi yêu cầu; màn hình nhận sẵn số của người gọi.
        Assert.True((await _app.Send(new StartFileSigningCommand("bc.pdf", new MemoryStream(SamplePdf()), SignerId, null))).IsSuccess);
        Assert.Equal(SignerId, (await _app.Send(new GetSigningAvailabilityQuery())).Value.SignerIdNumber);
    }

    // ---- Ca 1: ký thành công ----

    [Fact]
    public async Task Signing_a_reviewed_document_adds_a_signed_pdf_version_and_keeps_the_workflow_status()
    {
        await UseSignerAsync(_app);
        var (documentId, original) = await ReviewedDocumentAsync();

        var started = await _app.Send(new StartDocumentSigningCommand(documentId, SignerId));
        Assert.True(started.IsSuccess, started.IsFailure ? started.Error.Message : null);
        Assert.Equal("Pending", started.Value.Status);
        Assert.Matches("^EMS-[A-Z0-9]{6}$", started.Value.DisplayCode);

        await ExecuteAsync(started.Value.Id);

        var request = await _app.Sys(db => db.SigningRequests.SingleAsync());
        Assert.True(request.Status == SigningRequestStatus.Signed, request.Error);
        Assert.Null(request.SignerProtected); // số định danh xóa khi kết thúc
        Assert.Equal("Người ký thử", request.SignerName);
        Assert.Equal(started.Value.DisplayCode, _ca.LastDocId); // mã hiển thị gửi CA làm doc_id
        Assert.Equal(SignerId, _ca.LastUserId);

        var (document, versions) = await _app.Doc(async db =>
            (await db.Documents.SingleAsync(d => d.Id == documentId), await db.DocumentVersions.Where(v => v.DocumentId == documentId).OrderBy(v => v.VersionNumber).ToListAsync()));
        Assert.Equal(DocumentStatus.Reviewed, document.Status); // trạng thái quy trình giữ nguyên
        Assert.Equal(2, versions.Count);
        Assert.Equal(original, versions[0].Checksum); // bản gốc giữ nguyên
        Assert.EndsWith("-da-ky-so.pdf", versions[1].FileName);

        var signed = await ReadAsync(versions[1].StorageKey);
        AssertValidSignature(signed, _ca.Certificate);
        Assert.Contains("/Annots", Encoding.Latin1.GetString(signed)); // khung chữ ký hiện
        // Khung ở góc dưới bên phải trong lề NĐ 30/2020 (tọa độ PDF gốc dưới-trái): dưới 20 mm, phải 15 mm.
        var rect = Regex.Match(Encoding.Latin1.GetString(signed), @"/Rect\s*\[\s*([\d.]+)\s+([\d.]+)\s+([\d.]+)\s+([\d.]+)\s*\]");
        var box = Regex.Match(Encoding.Latin1.GetString(signed), @"/MediaBox\s*\[\s*0\s+0\s+([\d.]+)\s+([\d.]+)\s*\]");
        double R(int i) => double.Parse(rect.Groups[i].Value, System.Globalization.CultureInfo.InvariantCulture);
        var pageWidth = double.Parse(box.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        Assert.InRange(R(2), 56, 58); // 20 mm
        Assert.InRange(pageWidth - R(3), 42, 43.5); // 15 mm

        var status = await _app.Send(new GetDocumentSigningQuery(documentId));
        Assert.Equal("Signed", Assert.Single(status.Value).Status);
    }

    [Fact]
    public async Task Completion_is_idempotent_for_the_same_signed_file()
    {
        await UseSignerAsync(_app);
        var (documentId, _) = await ReviewedDocumentAsync();
        var started = await _app.Send(new StartDocumentSigningCommand(documentId, SignerId));
        await ExecuteAsync(started.Value.Id);
        var request = await _app.Sys(db => db.SigningRequests.SingleAsync());
        var stored = await _app.Doc(db => db.DocumentVersions.Where(v => v.DocumentId == documentId).OrderBy(v => v.VersionNumber).LastAsync());

        var again = await _app.WithScope(sp => sp.GetServices<ISigningCompletionHandler>().Single(h => h.SourceType == SigningSources.Document)
            .OnSignedAsync(new SignedFile(request.Id, documentId, stored.StorageKey, "x.pdf", stored.SizeBytes, stored.Checksum, "A", _app.User.UserId)));

        Assert.True(again.IsSuccess);
        Assert.Equal(2, await _app.Doc(db => db.DocumentVersions.CountAsync(v => v.DocumentId == documentId)));
    }

    // ---- Ca 2, 3, 5: từ chối, hết hạn, chữ ký không khớp ----

    [Theory]
    [InlineData(ScriptedSmartCa.Outcome.Reject, SigningRequestStatus.Rejected)]
    [InlineData(ScriptedSmartCa.Outcome.NeverConfirm, SigningRequestStatus.Expired)]
    [InlineData(ScriptedSmartCa.Outcome.WrongSignature, SigningRequestStatus.Failed)]
    public async Task Rejected_expired_or_mismatching_signatures_leave_the_document_untouched(ScriptedSmartCa.Outcome outcome, SigningRequestStatus expected)
    {
        await UseSignerAsync(_app);
        _ca.Next = outcome;
        var (documentId, _) = await ReviewedDocumentAsync();
        var started = await _app.Send(new StartDocumentSigningCommand(documentId, SignerId));

        await ExecuteAsync(started.Value.Id);

        var request = await _app.Sys(db => db.SigningRequests.SingleAsync());
        Assert.Equal(expected, request.Status);
        Assert.Null(request.OutputFileKey);
        Assert.Null(request.SignerProtected);
        Assert.False(string.IsNullOrWhiteSpace(request.Error));
        Assert.Equal(1, await _app.Doc(db => db.DocumentVersions.CountAsync(v => v.DocumentId == documentId)));
        Assert.Equal(DocumentStatus.Reviewed, await _app.Doc(db => db.Documents.Where(d => d.Id == documentId).Select(d => d.Status).SingleAsync()));
    }

    // ---- Ca 4: không có chứng thư còn hiệu lực → không gửi yêu cầu ký ----

    [Fact]
    public async Task Missing_certificate_fails_without_sending_a_sign_request()
    {
        await UseSignerAsync(_app);
        _ca.Next = ScriptedSmartCa.Outcome.NoCertificate;
        var (documentId, _) = await ReviewedDocumentAsync();
        var started = await _app.Send(new StartDocumentSigningCommand(documentId, SignerId));

        await ExecuteAsync(started.Value.Id);

        var request = await _app.Sys(db => db.SigningRequests.SingleAsync());
        Assert.Equal(SigningRequestStatus.Failed, request.Status);
        Assert.Contains("chứng thư", request.Error);
        Assert.Equal(0, _ca.SignCalls);
    }

    // ---- Ca 6, 7, 8, 9: điều kiện bắt đầu ký ----

    [Fact]
    public async Task Only_reviewed_documents_with_a_pdf_and_the_sign_permission_can_start()
    {
        await UseSignerAsync(_app);
        var (draftId, _) = await ReviewedDocumentAsync(review: false);
        Assert.Equal("DOC_DIGITAL_SIGN_NOT_ALLOWED", (await _app.Send(new StartDocumentSigningCommand(draftId, SignerId))).Error.Code);

        var (wordId, _) = await ReviewedDocumentAsync(pdf: false);
        Assert.Equal("DOC_DIGITAL_SIGN_NEEDS_PDF", (await _app.Send(new StartDocumentSigningCommand(wordId, SignerId))).Error.Code);

        var (documentId, _) = await ReviewedDocumentAsync();
        Assert.Contains("signerIdNumber", (await _app.Send(new StartDocumentSigningCommand(documentId, "12"))).Error.FieldErrors!.Keys);

        _app.Permissions.Denied.Add(DocumentPermissions.Sign);
        Assert.Equal(ErrorType.Forbidden, (await _app.Send(new StartDocumentSigningCommand(documentId, SignerId))).Error.Type);
        Assert.Equal(0, await _app.Sys(db => db.SigningRequests.CountAsync()));
    }

    [Fact]
    public async Task A_document_has_at_most_one_signing_waiting_for_confirmation()
    {
        await UseSignerAsync(_app);
        var (documentId, _) = await ReviewedDocumentAsync();
        Assert.True((await _app.Send(new StartDocumentSigningCommand(documentId, SignerId))).IsSuccess);

        Assert.Equal("SIGNING_ALREADY_ACTIVE", (await _app.Send(new StartDocumentSigningCommand(documentId, SignerId))).Error.Code);
    }

    [Fact]
    public async Task Disabled_signing_or_missing_master_key_is_reported_before_anything_is_stored()
    {
        using var disabled = new TestApp(configure: s => s.AddSingleton<ISettingsSecrets>(new Secrets()));
        Assert.Equal("SIGNING_DISABLED", (await disabled.Send(new StartFileSigningCommand("bc.pdf", new MemoryStream(SamplePdf()), SignerId, null))).Error.Code);

        using var noKey = new TestApp(configure: s =>
        {
            s.AddSingleton<ISettingsSecrets>(new Secrets { Available = false });
            s.Configure<SmartCaOptions>(o => o.Mode = "Fake");
        });
        Assert.Equal("SIGNING_MASTER_KEY_REQUIRED",
            (await noKey.Send(new StartFileSigningCommand("bc.pdf", new MemoryStream(SamplePdf()), SignerId, null))).Error.Code);
    }

    [Fact]
    public async Task Worker_leaves_the_request_waiting_while_it_does_not_yet_see_signing_enabled()
    {
        await UseSignerAsync(_app);
        var started = await _app.Send(new StartFileSigningCommand("bc.pdf", new MemoryStream(SamplePdf()), SignerId, null));
        var options = await _app.WithScope(sp => Task.FromResult(sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<SmartCaOptions>>().Value));
        options.Mode = "Disabled"; // Worker chưa đọc lại cấu hình mới (chu kỳ 30 giây)

        await ExecuteAsync(started.Value.Id);
        var waiting = await _app.Sys(db => db.SigningRequests.AsNoTracking().SingleAsync());
        Assert.Equal((SigningRequestStatus.Pending, false), (waiting.Status, waiting.IsClaimed));
        Assert.Equal(0, _ca.SignCalls);

        options.Mode = "Http";
        await ExecuteAsync(started.Value.Id);
        Assert.Equal(SigningRequestStatus.Signed, await _app.Sys(db => db.SigningRequests.Select(r => r.Status).SingleAsync()));
    }

    // ---- Ca 10: báo cáo PDF – chỉ người yêu cầu xem và tải ----

    [Fact]
    public async Task Report_pdf_is_signed_and_only_the_requester_can_see_and_download_it()
    {
        await UseSignerAsync(_app);
        var notPdf = await _app.Send(new StartFileSigningCommand("bc.pdf", new MemoryStream("xin chào"u8.ToArray()), SignerId, null));
        Assert.Equal("SIGNING_NOT_PDF", notPdf.Error.Code);

        var started = await _app.Send(new StartFileSigningCommand("bao-cao-nhan-su.pdf", new MemoryStream(SamplePdf()), SignerId, "Báo cáo nhân sự"));
        Assert.True(started.IsSuccess, started.IsFailure ? started.Error.Message : null);
        await ExecuteAsync(started.Value.Id);

        Assert.Equal("Signed", (await _app.Send(new GetMySigningRequestQuery(started.Value.Id))).Value.Status);
        var file = await _app.Send(new DownloadSignedFileQuery(started.Value.Id));
        Assert.Equal("bao-cao-nhan-su-da-ky.pdf", file.Value.FileName);
        using (var copy = new MemoryStream())
        {
            await file.Value.Content.CopyToAsync(copy);
            await file.Value.Content.DisposeAsync();
            AssertValidSignature(copy.ToArray(), _ca.Certificate);
        }

        var owner = _app.User.UserId;
        _app.User.UserId = Guid.NewGuid();
        Assert.Equal(ErrorType.NotFound, (await _app.Send(new GetMySigningRequestQuery(started.Value.Id))).Error.Type);
        Assert.Equal(ErrorType.NotFound, (await _app.Send(new DownloadSignedFileQuery(started.Value.Id))).Error.Type);
        Assert.Empty((await _app.Send(new ListMySigningRequestsQuery())).Value);
        _app.User.UserId = owner;
        Assert.Single((await _app.Send(new ListMySigningRequestsQuery())).Value);
    }

    // ---- Ca 11: không lộ bí mật ----

    [Fact]
    public async Task Signer_id_and_sp_password_never_appear_in_responses_or_audit()
    {
        await UseSignerAsync(_app);
        var (documentId, _) = await ReviewedDocumentAsync();
        var started = await _app.Send(new StartDocumentSigningCommand(documentId, SignerId));
        var stored = await _app.Sys(db => db.SigningRequests.SingleAsync());
        Assert.DoesNotContain(SignerId, stored.SignerProtected); // lưu bản mã hóa
        await ExecuteAsync(started.Value.Id);

        var everything = System.Text.Json.JsonSerializer.Serialize(started.Value)
            + System.Text.Json.JsonSerializer.Serialize((await _app.Send(new ListMySigningRequestsQuery())).Value)
            // Nhật ký của phân hệ ký số/văn bản (nhật ký tạo hồ sơ nhân viên của người ký thử ghi số CCCD đúng nghiệp vụ HR – không thuộc ca này).
            + string.Join('|', await _app.Sys(db => db.AuditLogs.Where(a => a.ResourceType != "Employee").Select(a => a.BeforeAfter ?? "").ToListAsync()));
        Assert.DoesNotContain(SignerId, everything);
        Assert.DoesNotContain("sp-secret", everything);
    }

    // ---- Chế độ giả lập (máy dev, UAT nội bộ) ----

    [Fact]
    public async Task Fake_mode_signs_with_a_generated_test_certificate()
    {
        using var fake = new TestApp(configure: s =>
        {
            s.AddSingleton<ISettingsSecrets>(new Secrets());
            s.Configure<SmartCaOptions>(o => { o.Mode = "Fake"; o.PollSeconds = 1; });
            s.AddSingleton<FakeSmartCaClient>();
            s.AddScoped<SigningExecutor>();
        });
        await UseSignerAsync(fake, "079200001234");
        var started = await fake.Send(new StartFileSigningCommand("bc.pdf", new MemoryStream(SamplePdf()), "079200001234", null));
        await fake.WithScope(async sp => { await sp.GetRequiredService<SigningExecutor>().ExecuteAsync(started.Value.Id, CancellationToken.None); return true; });

        var request = await fake.Sys(db => db.SigningRequests.SingleAsync());
        Assert.True(request.Status == SigningRequestStatus.Signed, request.Error);
        Assert.StartsWith("Người ký thử 079200001234", request.SignerName);
    }

    // ---- Hỗ trợ ----

    private Task ExecuteAsync(Guid id) =>
        _app.WithScope(async sp => { await sp.GetRequiredService<SigningExecutor>().ExecuteAsync(id, CancellationToken.None); return true; });

    private async Task<(Guid Id, string Checksum)> ReviewedDocumentAsync(bool review = true, bool pdf = true)
    {
        var bytes = pdf ? SamplePdf() : "PK\u0003\u0004 không phải PDF"u8.ToArray();
        var stored = await _app.WithScope(sp => sp.GetRequiredService<IFileStore>().PutAsync(_app.User.CompanyId, new MemoryStream(bytes)));
        return await _app.Doc(async db =>
        {
            var document = Document.Create(_app.User.CompanyId, "VB-" + Guid.NewGuid().ToString("N")[..6], "Quyết định thử ký số", "Quy_Trinh", "Noi_Bo");
            db.Documents.Add(document);
            db.DocumentVersions.Add(DocumentVersion.Create(_app.User.CompanyId, document.Id, 1, stored.StorageKey, pdf ? "quyet-dinh.pdf" : "quyet-dinh.docx",
                pdf ? "application/pdf" : "application/vnd.openxmlformats-officedocument.wordprocessingml.document", stored.SizeBytes, stored.Sha256, null, null));
            if (review) document.Review(hasVersion: true);
            await db.SaveChangesAsync();
            return (document.Id, stored.Sha256);
        });
    }

    private Task<byte[]> ReadAsync(string key) => _app.WithScope(async sp =>
    {
        await using var s = await sp.GetRequiredService<IFileStore>().OpenReadAsync(key);
        using var m = new MemoryStream();
        await s!.CopyToAsync(m);
        return m.ToArray();
    });

    internal static byte[] SamplePdf()
    {
        PdfFonts.Ensure(new PdfFontOptions());
        using var document = new PdfDocument();
        var page = document.AddPage();
        using (var gfx = XGraphics.FromPdfPage(page))
            gfx.DrawString("QUYẾT ĐỊNH thử ký số", new XFont(PdfFonts.Serif, 14), XBrushes.Black, new XPoint(80, 120));
        using var output = new MemoryStream();
        document.Save(output, false);
        return output.ToArray();
    }

    /// <summary>Kiểm chữ ký PAdES: ByteRange phủ cả tệp trừ chỗ chữ ký, CMS tách rời hợp lệ với chứng thư của người ký.</summary>
    internal static void AssertValidSignature(byte[] pdf, X509Certificate2 expected)
    {
        var text = Encoding.Latin1.GetString(pdf);
        var range = Regex.Match(text, @"/ByteRange\s*\[\s*(\d+)\s+(\d+)\s+(\d+)\s+(\d+)\s*\]");
        Assert.True(range.Success, "Không có /ByteRange");
        int a = int.Parse(range.Groups[1].Value), b = int.Parse(range.Groups[2].Value), c = int.Parse(range.Groups[3].Value), d = int.Parse(range.Groups[4].Value);
        Assert.Equal(0, a);
        Assert.Equal(pdf.Length, c + d);
        var content = pdf[a..(a + b)].Concat(pdf[c..(c + d)]).ToArray();
        var hex = text[(b + 1)..(c - 1)]; // giữa "<" và ">"
        var der = Convert.FromHexString(hex);
        var length = new AsnReader(der, AsnEncodingRules.BER).PeekEncodedValue().Length; // bỏ phần đệm 0 phía sau
        var cms = new SignedCms(new ContentInfo(content), detached: true);
        cms.Decode(der[..length]);
        cms.CheckSignature(verifySignatureOnly: true);
        Assert.Equal(expected.Thumbprint, cms.SignerInfos[0].Certificate!.Thumbprint);
    }

    private sealed class Secrets : ISettingsSecrets
    {
        private readonly SettingsCipher _cipher = new(Convert.ToBase64String(new byte[32].Select((_, i) => (byte)(i + 7)).ToArray()));

        public bool Available { get; init; } = true;

        public string Protect(string value) => _cipher.Protect(value);

        public string? Unprotect(string protectedValue) => _cipher.Unprotect(protectedValue);
    }

    /// <summary>CA giả lập theo hợp đồng SP769: chứng thư RSA tự ký; ký hash sau lần hỏi trạng thái đầu (hoặc từ chối / không xác nhận / ký sai).</summary>
    public sealed class ScriptedSmartCa : ISmartCaClient
    {
        public enum Outcome { Sign, Reject, NeverConfirm, WrongSignature, NoCertificate }

        private readonly FixedClock _clock;
        private readonly RSA _key = RSA.Create(2048);
        private byte[]? _hash;

        public ScriptedSmartCa(FixedClock clock)
        {
            _clock = clock;
            var request = new CertificateRequest("CN=Người ký thử, C=VN", _key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            Certificate = request.CreateSelfSigned(clock.GetUtcNow().AddDays(-1), clock.GetUtcNow().AddYears(1));
        }

        public X509Certificate2 Certificate { get; }

        public Outcome Next { get; set; } = Outcome.Sign;

        public int SignCalls { get; private set; }

        public string? LastDocId { get; private set; }

        public string? LastUserId { get; private set; }

        public Task<SmartCaCertificate?> GetCertificateAsync(string userId, CancellationToken cancellationToken) =>
            Task.FromResult(Next == Outcome.NoCertificate ? null : new SmartCaCertificate("5401", Certificate, []));

        public Task<string> SignHashAsync(string userId, string serialNumber, byte[] hash, string docId, string? description, CancellationToken cancellationToken)
        {
            SignCalls++;
            (LastUserId, LastDocId, _hash) = (userId, docId, hash);
            return Task.FromResult("TRAN-1");
        }

        public Task<SmartCaStatus> GetStatusAsync(string transactionId, CancellationToken cancellationToken) => Task.FromResult(Next switch
        {
            Outcome.Reject => new SmartCaStatus("Rejected", null, "user_rejected"),
            Outcome.NeverConfirm => Advance(),
            Outcome.WrongSignature => new SmartCaStatus("Signed", _key.SignHash(SHA256.HashData("khác"u8), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1), "SUCCESS"),
            _ => new SmartCaStatus("Signed", _key.SignHash(_hash!, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1), "SUCCESS"),
        });

        private SmartCaStatus Advance()
        {
            _clock.Now = _clock.Now.AddMinutes(20); // quá hạn chờ xác nhận
            return new SmartCaStatus("Waiting", null, "sig_wait_for_user_confirm");
        }
    }
}
