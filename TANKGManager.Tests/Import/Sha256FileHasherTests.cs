using TANKGManager.Core.Exceptions;
using TANKGManager.Infrastructure.Import;

namespace TANKGManager.Tests.Import;

public sealed class Sha256FileHasherTests : IDisposable
{
    private readonly string _tempDir;

    public Sha256FileHasherTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"tankg_hash_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    [Fact]
    public async Task ComputeSha256Async_ReturnsConsistentHashForSameContent()
    {
        var fileA = Path.Combine(_tempDir, "a.wav");
        var fileB = Path.Combine(_tempDir, "b.wav");
        TestWavGenerator.CreateSilentWav(fileA, durationMs: 250);
        File.Copy(fileA, fileB);

        var hasher = new Sha256FileHasher();
        var hashA1 = await hasher.ComputeSha256Async(fileA);
        var hashA2 = await hasher.ComputeSha256Async(fileA);
        var hashB = await hasher.ComputeSha256Async(fileB);

        Assert.Equal(64, hashA1.Length);
        Assert.Equal(hashA1, hashA2);
        Assert.Equal(hashA1, hashB);
    }

    [Fact]
    public async Task ComputeSha256Async_ThrowsWhenFileDoesNotExist()
    {
        var hasher = new Sha256FileHasher();
        var missingPath = Path.Combine(_tempDir, "missing.wav");

        await Assert.ThrowsAsync<AudioFileAccessException>(() => hasher.ComputeSha256Async(missingPath));
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }
}
