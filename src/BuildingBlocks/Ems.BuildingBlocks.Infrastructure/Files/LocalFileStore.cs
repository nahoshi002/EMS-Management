using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Ems.BuildingBlocks.Application.Files;
using Microsoft.Extensions.Options;

namespace Ems.BuildingBlocks.Infrastructure.Files;

public sealed class LocalFileStoreOptions
{
    public const string SectionName = "FileStore:Local";

    /// <summary>Thư mục gốc. Trống → %LOCALAPPDATA%/EMS/files (chỉ hợp cho Dev; production chọn theo KT-04).</summary>
    public string? RootPath { get; set; }

    public string ResolveRoot() => string.IsNullOrWhiteSpace(RootPath)
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EMS", "files")
        : Path.GetFullPath(RootPath);
}

/// <summary>
/// Kho tệp trên thư mục cục bộ/NAS (ADR-0005 phương án 2): tên tệp theo SHA-256, ghi một lần, không ghi đè, không xóa.
/// Khóa có dạng <c>{Company_ID}/{2 ký tự đầu băm}/{băm}</c>; cùng nội dung trong một công ty dùng chung một tệp.
/// </summary>
public sealed partial class LocalFileStore(IOptions<LocalFileStoreOptions> options) : IFileStore
{
    private readonly string _root = options.Value.ResolveRoot();

    [GeneratedRegex("^[0-9a-f]{32}/[0-9a-f]{2}/[0-9a-f]{64}$")]
    private static partial Regex KeyPattern();

    public async Task<StoredFile> PutAsync(Guid companyId, Stream content, CancellationToken cancellationToken = default)
    {
        var tempDirectory = Path.Combine(_root, ".incoming");
        Directory.CreateDirectory(tempDirectory);
        var tempPath = Path.Combine(tempDirectory, Guid.NewGuid().ToString("N"));

        try
        {
            string sha;
            long size;
            await using (var temp = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            using (var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
            {
                var buffer = new byte[81920];
                int read;
                while ((read = await content.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    hash.AppendData(buffer, 0, read);
                    await temp.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                }
                size = temp.Length;
                sha = Convert.ToHexStringLower(hash.GetHashAndReset());
            }

            var key = $"{companyId:N}/{sha[..2]}/{sha}";
            var target = PathOf(key);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            if (!File.Exists(target))
            {
                try
                {
                    File.Move(tempPath, target, overwrite: false);
                    File.SetAttributes(target, FileAttributes.ReadOnly);
                }
                catch (IOException) when (File.Exists(target))
                {
                    // Lưu song song cùng nội dung: tệp đã có, giữ bản cũ (không ghi đè).
                }
            }
            return new StoredFile(key, sha, size);
        }
        finally
        {
            if (File.Exists(tempPath)) File.Delete(tempPath);
        }
    }

    public Task<Stream?> OpenReadAsync(string storageKey, CancellationToken cancellationToken = default)
    {
        if (!KeyPattern().IsMatch(storageKey)) return Task.FromResult<Stream?>(null);
        var path = PathOf(storageKey);
        return Task.FromResult<Stream?>(File.Exists(path)
            ? new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true)
            : null);
    }

    private string PathOf(string key) => Path.Combine(_root, key.Replace('/', Path.DirectorySeparatorChar));
}
