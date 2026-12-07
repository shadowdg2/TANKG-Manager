using TANKGManager.Core.Models;
using TANKGManager.Infrastructure.Library;
using TANKGManager.Tests.Import;

namespace TANKGManager.Tests.Library;

public sealed class TagLibAlbumArtServiceTests : IDisposable
{
    // Assinatura PNG mínima (o serviço só copia os bytes; não precisa ser uma imagem decodificável).
    private static readonly byte[] PngBytes = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4];

    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"tankg_art_{Guid.NewGuid():N}");
    private string CacheDir => Path.Combine(_dir, "covers");

    public TagLibAlbumArtServiceTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private static Track MakeTrack(string path, bool offline = false) =>
        new(Guid.NewGuid(), path, $"hash{Guid.NewGuid():N}", "T", "A", "B", 1, 500, offline, DateTimeOffset.UtcNow);

    [Theory]
    [InlineData("image/png", ".png")]
    [InlineData("image/jpeg", ".jpg")]
    [InlineData("image/JPG", ".jpg")]
    [InlineData("image/bmp", ".bmp")]
    [InlineData("image/gif", ".gif")]
    public void GetExtension_UsesMimeType(string mime, string expected)
    {
        Assert.Equal(expected, TagLibAlbumArtService.GetExtension(mime, []));
    }

    [Fact]
    public void GetExtension_FallsBackToFileSignature()
    {
        Assert.Equal(".png", TagLibAlbumArtService.GetExtension(null, PngBytes));
        Assert.Equal(".jpg", TagLibAlbumArtService.GetExtension("", [0xFF, 0xD8, 0xFF]));
        Assert.Equal(".img", TagLibAlbumArtService.GetExtension("application/octet-stream", [1, 2, 3]));
    }

    [Fact]
    public async Task GetAlbumArtPath_ExtractsEmbeddedCoverOnceAndCachesIt()
    {
        var wav = Path.Combine(_dir, "com_capa.wav");
        TestWavGenerator.CreateSilentWav(wav, 300);
        using (var file = TagLib.File.Create(wav))
        {
            file.Tag.Pictures =
            [
                new TagLib.Picture(new TagLib.ByteVector(PngBytes))
                {
                    Type = TagLib.PictureType.FrontCover,
                    MimeType = "image/png"
                }
            ];
            file.Save();
        }

        var track = MakeTrack(wav);
        var service = new TagLibAlbumArtService(CacheDir);

        var path = await service.GetAlbumArtPathAsync(track);

        Assert.NotNull(path);
        Assert.EndsWith(".png", path);
        Assert.Equal(PngBytes, await File.ReadAllBytesAsync(path));

        // Outra instância (novo início do app) reaproveita o arquivo do cache, mesmo sem o áudio.
        File.Delete(wav);
        var again = await new TagLibAlbumArtService(CacheDir).GetAlbumArtPathAsync(track);
        Assert.Equal(path, again);
    }

    [Fact]
    public async Task GetAlbumArtPath_FileWithoutCover_ReturnsNull()
    {
        var wav = Path.Combine(_dir, "sem_capa.wav");
        TestWavGenerator.CreateSilentWav(wav, 300);

        var path = await new TagLibAlbumArtService(CacheDir).GetAlbumArtPathAsync(MakeTrack(wav));
        Assert.Null(path);
    }

    [Fact]
    public async Task GetAlbumArtPath_OfflineOrMissingFile_ReturnsNull()
    {
        var service = new TagLibAlbumArtService(CacheDir);
        Assert.Null(await service.GetAlbumArtPathAsync(MakeTrack(Path.Combine(_dir, "nao_existe.mp3"))));
        Assert.Null(await service.GetAlbumArtPathAsync(MakeTrack(Path.Combine(_dir, "x.mp3"), offline: true)));
    }

    [Fact]
    public async Task GetAlbumArtPath_CorruptFile_ReturnsNull()
    {
        var bogus = Path.Combine(_dir, "corrompido.mp3");
        await File.WriteAllBytesAsync(bogus, [1, 2, 3, 4, 5]);

        Assert.Null(await new TagLibAlbumArtService(CacheDir).GetAlbumArtPathAsync(MakeTrack(bogus)));
    }
}
