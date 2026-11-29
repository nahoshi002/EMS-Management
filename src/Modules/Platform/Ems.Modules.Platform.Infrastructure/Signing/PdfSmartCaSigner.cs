using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using Ems.BuildingBlocks.Infrastructure.Documents;
using PdfSharp.Drawing;
using PdfSharp.Pdf.Annotations;
using PdfSharp.Pdf.IO;
using PdfSharp.Pdf.Signatures;

namespace Ems.Modules.Platform.Infrastructure.Signing;

/// <summary>
/// Khóa RSA nằm ở CA: SignedCms tính thuộc tính đã ký và gọi <see cref="SignHash"/> với SHA-256 của chúng ("second hash") – lớp này chuyển yêu cầu sang
/// VNPT SmartCA, chờ người ký xác nhận và kiểm chữ ký trả về bằng khóa công khai của chứng thư trước khi dùng.
/// </summary>
internal sealed class RemoteRsa(X509Certificate2 certificate, Func<byte[], byte[]> signRemotely) : RSA
{
    private readonly RSA _public = certificate.GetRSAPublicKey() ?? throw new SmartCaException("Chứng thư số không dùng khóa RSA – EMS chưa hỗ trợ.");

    public override int KeySize { get => _public.KeySize; set { } }

    public override KeySizes[] LegalKeySizes => _public.LegalKeySizes;

    public override RSAParameters ExportParameters(bool includePrivateParameters) =>
        includePrivateParameters ? throw new CryptographicException("Khóa riêng nằm ở VNPT SmartCA.") : _public.ExportParameters(false);

    public override void ImportParameters(RSAParameters parameters) => throw new NotSupportedException();

    public override byte[] SignHash(byte[] hash, HashAlgorithmName hashAlgorithm, RSASignaturePadding padding)
    {
        if (hashAlgorithm != HashAlgorithmName.SHA256 || padding != RSASignaturePadding.Pkcs1)
            throw new CryptographicException("VNPT SmartCA ký SHA-256 với RSA PKCS#1 v1.5.");
        var signature = signRemotely(hash);
        if (!_public.VerifyHash(hash, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))
            throw new SigningStoppedException("Failed", "Chữ ký VNPT SmartCA trả về không khớp chứng thư số của người ký – không lưu tệp.");
        return signature;
    }

    public override bool VerifyHash(byte[] hash, byte[] signature, HashAlgorithmName hashAlgorithm, RSASignaturePadding padding) =>
        _public.VerifyHash(hash, signature, hashAlgorithm, padding);

    public override byte[] Decrypt(byte[] data, RSAEncryptionPadding padding) => throw new NotSupportedException();

    public override byte[] Encrypt(byte[] data, RSAEncryptionPadding padding) => _public.Encrypt(data, padding);

    protected override void Dispose(bool disposing)
    {
        if (disposing) _public.Dispose();
        base.Dispose(disposing);
    }
}

/// <summary>Lượt ký dừng có chủ đích (người ký từ chối, hết hạn, lỗi CA) – <see cref="Status"/> là trạng thái kết thúc của lượt ký.</summary>
internal sealed class SigningStoppedException(string status, string message) : Exception(message)
{
    public string Status { get; } = status;
}

/// <summary>
/// Ký PDF theo PAdES (CMS tách rời, adbe.pkcs7.detached) bằng PDFsharp 6.2.4 (MIT): khung chữ ký hiện ở trang cuối, góc dưới bên phải (khối ký thể thức
/// NĐ 30/2020). PDFsharp tính vùng ByteRange, SignedCms dựng chữ ký với chứng thư + chuỗi CA của SmartCA.
/// </summary>
internal static class PdfSmartCaSigner
{
    /// <summary>Chỗ dành cho chữ ký trong PDF: chữ ký RSA 2048 + chứng thư + chuỗi CA (~5 KB) – để dư.</summary>
    private const int SignatureSize = 16 * 1024;

    public static async Task<byte[]> SignAsync(byte[] pdf, SmartCaCertificate certificate, string signerName, DateTimeOffset signingTime,
        PdfFontOptions fonts, Func<byte[], byte[]> signRemotely)
    {
        PdfFonts.Ensure(fonts);
        using var input = new MemoryStream(pdf);
        using var document = PdfReader.Open(input, PdfDocumentOpenMode.Modify);
        var pageIndex = document.PageCount - 1;
        var page = document.Pages[pageIndex];
        // Góc dưới bên phải trong lề NĐ 30/2020 (phải 15 mm, dưới 20 mm): 75 × 22 mm. PDFsharp đặt /Rect theo tọa độ PDF (gốc ở góc DƯỚI bên trái).
        double Mm(double v) => v * 72 / 25.4;
        var width = Mm(75);
        var height = Mm(22);
        var rect = new XRect(page.Width.Point - Mm(15) - width, Mm(20), width, height);
        var local = Ems.SharedKernel.Time.EmsTime.ToLocal(signingTime);
        var options = new DigitalSignatureOptions
        {
            PageIndex = pageIndex,
            Rectangle = rect,
            Reason = "Ký số văn bản",
            Location = "EMS",
            ContactInfo = signerName,
            AppName = "EMS NAH Management",
            AppearanceHandler = new SignatureAppearance(signerName, local),
        };
        DigitalSignatureHandler.ForDocument(document, new SmartCaCmsSigner(certificate, signerName, signingTime, signRemotely), options);
        using var output = new MemoryStream();
        await document.SaveAsync(output, false);
        return output.ToArray();
    }

    private sealed class SmartCaCmsSigner(SmartCaCertificate certificate, string signerName, DateTimeOffset signingTime, Func<byte[], byte[]> signRemotely)
        : IDigitalSigner
    {
        public string CertificateName => signerName;

        public Task<int> GetSignatureSizeAsync() => Task.FromResult(SignatureSize);

        public Task<byte[]> GetSignatureAsync(Stream stream)
        {
            using var buffer = new MemoryStream();
            // RangedStream của PDFsharp báo CanSeek nhưng không cho tua – đọc tuần tự.
            try { stream.Position = 0; } catch (NotSupportedException) { }
            var chunk = new byte[81920];
            int read;
            while ((read = stream.Read(chunk, 0, chunk.Length)) > 0) buffer.Write(chunk, 0, read);
            var cms = new SignedCms(new ContentInfo(buffer.ToArray()), detached: true);
            using var key = new RemoteRsa(certificate.Certificate, signRemotely);
            var signer = new System.Security.Cryptography.Pkcs.CmsSigner(SubjectIdentifierType.IssuerAndSerialNumber, certificate.Certificate, key)
            {
                DigestAlgorithm = new Oid("2.16.840.1.101.3.4.2.1"), // SHA-256
                IncludeOption = X509IncludeOption.EndCertOnly,
            };
            foreach (var ca in certificate.Chain) signer.Certificates.Add(ca);
            signer.SignedAttributes.Add(new Pkcs9SigningTime(signingTime.UtcDateTime));
            cms.ComputeSignature(signer, silent: true);
            return Task.FromResult(cms.Encode());
        }
    }

    /// <summary>Khung chữ ký: "Ký bởi: …", "Ngày ký: …", tổ chức chứng thực (giống mẫu hiển thị của VNPT SmartCA).</summary>
    private sealed class SignatureAppearance(string signerName, DateTimeOffset signedAt) : IAnnotationAppearanceHandler
    {
        public void DrawAppearance(XGraphics gfx, XRect rect)
        {
            var red = XColor.FromArgb(200, 30, 30);
            gfx.DrawRectangle(new XPen(red, 0.8), new XRect(0.5, 0.5, rect.Width - 1, rect.Height - 1));
            // Tên dài (tên tổ chức trong chứng thư) thì thu nhỏ chữ cho vừa khung.
            var size = 9.0;
            while (size > 6 && gfx.MeasureString("Ký bởi: " + signerName, new XFont(PdfFonts.Serif, size, XFontStyleEx.Bold)).Width > rect.Width - 10) size -= 0.5;
            var bold = new XFont(PdfFonts.Serif, size, XFontStyleEx.Bold);
            var normal = new XFont(PdfFonts.Serif, 8.5, XFontStyleEx.Regular);
            var brush = new XSolidBrush(red);
            var y = 13.0;
            gfx.DrawString("Ký bởi: " + signerName, bold, brush, new XPoint(5, y));
            y += 13;
            gfx.DrawString($"Ngày ký: {signedAt:dd/MM/yyyy HH:mm}", normal, brush, new XPoint(5, y));
            y += 12;
            gfx.DrawString("Chữ ký số VNPT SmartCA", normal, brush, new XPoint(5, y));
        }
    }
}
