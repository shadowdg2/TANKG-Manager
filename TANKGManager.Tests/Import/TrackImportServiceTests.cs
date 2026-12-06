using TANKGManager.Core.Exceptions;
using TANKGManager.Infrastructure.Import;
using TANKGManager.Infrastructure.Persistence;
using TANKGManager.Tests.Persistence;

namespace TANKGManager.Tests.Import;

public sealed class TrackImportServiceTests : IDisposable
{
    private readonly string _tempDir;

    public TrackImportServiceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"tankg_import_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    [Fact]
    public async Task ImportTrackAsync_ImportsValidWavAndPersistsInSqlite()
    {
        var db = new TempSqliteDatabase();
        await db.InitializeAsync();
        try
        {
            var wavPath = Path.Combine(_tempDir, "RiffBase.wav");
            TestWavGenerator.CreateSilentWav(wavPath, durationMs: 500);

            var trackRepo = new SqliteTrackRepository(db.ConnectionFactory);
            var service = new TrackImportService(trackRepo, new TagLibAudioMetadataReader(), new Sha256FileHasher());

            var imported = await service.ImportTrackAsync(wavPath);
            var loaded = await trackRepo.GetByIdAsync(imported.Id);

            Assert.NotNull(loaded);
            Assert.Equal("RiffBase", loaded!.Title);
            Assert.Equal("Artista Desconhecido", loaded.Artist);
            Assert.Equal("Álbum Desconhecido", loaded.Album);
            Assert.False(loaded.IsOffline);
            Assert.InRange(loaded.DurationMs, 450, 550);
            Assert.Equal(64, loaded.FileHash.Length);
        }
        finally
        {
            await db.DisposeAsync();
        }
    }

    [Fact]
    public async Task ImportTrackAsync_RejectsMissingFileAndUnsupportedExtensions()
    {
        var db = new TempSqliteDatabase();
        await db.InitializeAsync();
        try
        {
            var trackRepo = new SqliteTrackRepository(db.ConnectionFactory);
            var service = new TrackImportService(trackRepo, new TagLibAudioMetadataReader(), new Sha256FileHasher());

            var missingFile = Path.Combine(_tempDir, "nao_existe.mp3");
            await Assert.ThrowsAsync<AudioFileAccessException>(() => service.ImportTrackAsync(missingFile));

            var txtFile = Path.Combine(_tempDir, "notas.txt");
            await File.WriteAllTextAsync(txtFile, "conteudo");
            await Assert.ThrowsAsync<UnsupportedAudioFormatException>(() => service.ImportTrackAsync(txtFile));

            var oggFile = Path.Combine(_tempDir, "audio.ogg");
            await File.WriteAllBytesAsync(oggFile, [1, 2, 3, 4]);
            await Assert.ThrowsAsync<UnsupportedAudioFormatException>(() => service.ImportTrackAsync(oggFile));
        }
        finally
        {
            await db.DisposeAsync();
        }
    }

    [Fact]
    public async Task ImportTrackAsync_BlocksDuplicatePathAndDuplicateHash()
    {
        var db = new TempSqliteDatabase();
        await db.InitializeAsync();
        try
        {
            var wavOriginal = Path.Combine(_tempDir, "Original.wav");
            var wavCopy = Path.Combine(_tempDir, "CopiaComOutroNome.wav");
            TestWavGenerator.CreateSilentWav(wavOriginal, durationMs: 400);
            File.Copy(wavOriginal, wavCopy);

            var trackRepo = new SqliteTrackRepository(db.ConnectionFactory);
            var service = new TrackImportService(trackRepo, new TagLibAudioMetadataReader(), new Sha256FileHasher());

            await service.ImportTrackAsync(wavOriginal);

            // Mesmo arquivo
            await Assert.ThrowsAsync<DuplicateEntityException>(() => service.ImportTrackAsync(wavOriginal));

            // Arquivo copiado com outro nome, mas mesmo conteúdo/hash
            await Assert.ThrowsAsync<DuplicateEntityException>(() => service.ImportTrackAsync(wavCopy));
        }
        finally
        {
            await db.DisposeAsync();
        }
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }
}
