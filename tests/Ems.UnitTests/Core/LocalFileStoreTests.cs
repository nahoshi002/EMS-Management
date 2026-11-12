using System.Security.Cryptography;
using Ems.BuildingBlocks.Infrastructure.Files;
using Microsoft.Extensions.Options;

namespace Ems.UnitTests.Core;

/// <summary>ADR-0005: kho tệp chỉ ghi thêm, khóa theo SHA-256, không lộ đường dẫn tùy ý.</summary>
public sealed class LocalFileStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "ems-tests", Guid.NewGuid().ToString("N"));
    private readonly LocalFileStore _store;

    public LocalFileStoreTests() => _store = new LocalFileStore(Options.Create(new LocalFileStoreOptions { RootPath = _root }));

    [Fact]
    public async Task Put_returns_sha256_and_same_content_reuses_same_key()
    {
        var company = Guid.NewGuid();
        var bytes = "%PDF-1.7 nội dung"u8.ToArray();

        var first = await _store.PutAsync(company, new MemoryStream(bytes));
        var second = await _store.PutAsync(company, new MemoryStream(bytes));

        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(bytes)), first.Sha256);
        Assert.Equal(bytes.Length, first.SizeBytes);
        Assert.Equal(first.StorageKey, second.StorageKey);
        Assert.StartsWith($"{company:N}/", first.StorageKey);

        await using var read = await _store.OpenReadAsync(first.StorageKey);
        using var buffer = new MemoryStream();
        await read!.CopyToAsync(buffer);
        Assert.Equal(bytes, buffer.ToArray());
    }

    [Theory]
    [InlineData("../../Windows/win.ini")]
    [InlineData("abc")]
    [InlineData("")]
    public async Task Open_rejects_keys_outside_store_format(string key)
    {
        Assert.Null(await _store.OpenReadAsync(key));
    }

    public void Dispose()
    {
        if (!Directory.Exists(_root)) return;
        foreach (var file in Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories)) File.SetAttributes(file, FileAttributes.Normal);
        Directory.Delete(_root, true);
    }
}
