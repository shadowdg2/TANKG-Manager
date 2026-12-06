using TANKGManager.Infrastructure.Import;

namespace TANKGManager.Tests.Import;

public sealed class TagLibAudioMetadataReaderTests : IDisposable
{
    private readonly string _tempDir;

    public TagLibAudioMetadataReaderTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"tankg_meta_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    [Fact]
    public void ReadMetadata_AppliesFallbacksWhenTagsAreMissing()
    {
        var wavPath = Path.Combine(_tempDir, "Minha Musica Teste.wav");
        TestWavGenerator.CreateSilentWav(wavPath, durationMs: 500);

        var reader = new TagLibAudioMetadataReader();
        var metadata = reader.ReadMetadata(wavPath);

        Assert.Equal("Minha Musica Teste", metadata.Title);
        Assert.Equal("Artista Desconhecido", metadata.Artist);
        Assert.Equal("Álbum Desconhecido", metadata.Album);
        Assert.Null(metadata.TrackNumber);
        Assert.InRange(metadata.DurationMs, 450, 550);
    }

    [Fact]
    public void ReadMetadata_ExtractsPopulatedTags()
    {
        var wavPath = Path.Combine(_tempDir, "raw_filename.wav");
        TestWavGenerator.CreateSilentWav(wavPath, durationMs: 1000);

        using (var tagFile = TagLib.File.Create(wavPath))
        {
            tagFile.Tag.Title = "Back in Black";
            tagFile.Tag.Performers = ["AC/DC"];
            tagFile.Tag.Album = "Back in Black";
            tagFile.Tag.Track = 6;
            tagFile.Save();
        }

        var reader = new TagLibAudioMetadataReader();
        var metadata = reader.ReadMetadata(wavPath);

        Assert.Equal("Back in Black", metadata.Title);
        Assert.Equal("AC/DC", metadata.Artist);
        Assert.Equal("Back in Black", metadata.Album);
        Assert.Equal(6, metadata.TrackNumber);
        Assert.InRange(metadata.DurationMs, 950, 1050);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }
}
