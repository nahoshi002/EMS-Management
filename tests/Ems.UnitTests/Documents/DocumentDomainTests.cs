using Ems.Modules.Documents.Application;
using Ems.Modules.Documents.Domain;
using Ems.SharedKernel.Domain;
using Microsoft.Extensions.Configuration;

namespace Ems.UnitTests.Documents;

public class DocumentDomainTests
{
    private static readonly Guid Company = Guid.NewGuid();
    private static readonly string Sha = new('a', 64);

    private static DocumentVersion Version(int number, DateOnly? from, DateOnly? to = null) =>
        DocumentVersion.Create(Company, Guid.NewGuid(), number, "key", "a.pdf", "application/pdf", 10, Sha, from, to);

    [Fact]
    public void D16_effective_range_is_half_open()
    {
        var v = Version(1, new DateOnly(2026, 1, 1), new DateOnly(2026, 7, 1));
        Assert.False(v.IsEffectiveOn(new DateOnly(2025, 12, 31)));
        Assert.True(v.IsEffectiveOn(new DateOnly(2026, 1, 1)));
        Assert.True(v.IsEffectiveOn(new DateOnly(2026, 6, 30)));
        Assert.False(v.IsEffectiveOn(new DateOnly(2026, 7, 1)));
    }

    [Fact]
    public void FR_DOC_004_highest_version_wins_when_ranges_overlap()
    {
        var v1 = Version(1, null);
        var v2 = Version(2, new DateOnly(2026, 6, 1));
        Assert.Same(v1, DocumentVersionRules.CurrentOn([v1, v2], new DateOnly(2026, 5, 31)));
        Assert.Same(v2, DocumentVersionRules.CurrentOn([v2, v1], new DateOnly(2026, 6, 1)));
    }

    [Fact]
    public void Version_rejects_inverted_range_and_bad_checksum()
    {
        Assert.Throws<DomainException>(() => Version(1, new DateOnly(2026, 2, 1), new DateOnly(2026, 1, 1)));
        Assert.Throws<DomainException>(() =>
            DocumentVersion.Create(Company, Guid.NewGuid(), 1, "key", "a.pdf", "application/pdf", 10, "abc", null, null));
    }

    [Fact]
    public void Version_keeps_only_file_name_not_client_path()
    {
        var v = DocumentVersion.Create(Company, Guid.NewGuid(), 1, "key", @"C:\Users\x\quy-trinh.pdf", "application/pdf", 10, Sha, null, null);
        Assert.Equal("quy-trinh.pdf", v.FileName);
    }

    [Fact]
    public void Configured_extensions_replace_defaults_instead_of_appending()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Documents:AllowedExtensions:0"] = ".pdf" })
            .Build();
        var options = new DocumentOptions();
        configuration.GetSection("Documents").Bind(options);

        Assert.Equal(new[] { ".pdf" }, options.EffectiveExtensions);
        Assert.Contains(".docx", new DocumentOptions().EffectiveExtensions);
    }

    [Fact]
    public void AC08_status_machine_allowed_and_blocked_transitions()
    {
        var document = Document.Create(Company, "QT-01", "Quy trình", "Quy_Trinh", "Noi_Bo");
        Assert.Throws<DomainException>(() => document.Sign());     // Draft → Signed bị chặn
        Assert.Throws<DomainException>(() => document.Archive());  // Draft → Archived bị chặn

        document.Review(hasVersion: true);
        Assert.Throws<DomainException>(() => document.UpdateMetadata("QT-01", "X", "Quy_Trinh", "Noi_Bo"));
        document.Publish();
        Assert.Throws<DomainException>(() => document.Review(hasVersion: true));
        document.Supersede();
        document.Archive();
        Assert.Equal(DocumentStatus.Archived, document.Status);
        Assert.Throws<DomainException>(() => document.Publish()); // không phát hành lại bản đã lưu trữ
    }
}
