using TANKGManager.Core.Exceptions;
using TANKGManager.Core.Models;
using TANKGManager.Infrastructure.Import;
using TANKGManager.Infrastructure.Library;
using TANKGManager.Infrastructure.Persistence;
using TANKGManager.Tests.Import;
using TANKGManager.Tests.Persistence;

namespace TANKGManager.Tests.Library;

public sealed class LibraryIntegrityServiceTests : IDisposable
{
    private readonly string _tempDir;

    public LibraryIntegrityServiceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"tankg_integrity_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    [Fact]
    public async Task VerifyLibraryAsync_MarksMissingFilesOfflineAndRestoresWhenReturned()
    {
        var db = new TempSqliteDatabase();
        await db.InitializeAsync();
        try
        {
            var wav1 = Path.Combine(_tempDir, "Song1.wav");
            var wav2 = Path.Combine(_tempDir, "Song2.wav");
            var backupPath = Path.Combine(_tempDir, "Song1_backup.wav");
            TestWavGenerator.CreateSilentWav(wav1, durationMs: 300);
            TestWavGenerator.CreateSilentWav(wav2, durationMs: 500);

            var trackRepo = new SqliteTrackRepository(db.ConnectionFactory);
            var importService = new TrackImportService(trackRepo, new TagLibAudioMetadataReader(), new Sha256FileHasher());
            var integrityService = new LibraryIntegrityService(trackRepo, new Sha256FileHasher());

            var track1 = await importService.ImportTrackAsync(wav1);
            var track2 = await importService.ImportTrackAsync(wav2);

            // Move wav1 para fora do caminho original
            File.Move(wav1, backupPath);

            var firstScan = await integrityService.VerifyLibraryAsync();
            Assert.Equal(2, firstScan.TotalTracksChecked);
            Assert.Equal(1, firstScan.MarkedOfflineCount);
            Assert.Equal(0, firstScan.RestoredOnlineCount);
            Assert.Equal(1, firstScan.TotalOfflineCount);

            Assert.True((await trackRepo.GetByIdAsync(track1.Id))!.IsOffline);
            Assert.False((await trackRepo.GetByIdAsync(track2.Id))!.IsOffline);

            // Retorna wav1 para o caminho original
            File.Move(backupPath, wav1);

            var secondScan = await integrityService.VerifyLibraryAsync();
            Assert.Equal(2, secondScan.TotalTracksChecked);
            Assert.Equal(0, secondScan.MarkedOfflineCount);
            Assert.Equal(1, secondScan.RestoredOnlineCount);
            Assert.Equal(0, secondScan.TotalOfflineCount);

            Assert.False((await trackRepo.GetByIdAsync(track1.Id))!.IsOffline);
        }
        finally
        {
            await db.DisposeAsync();
        }
    }

    [Fact]
    public async Task RelinkTrackAsync_PreservesTrackIdSetlistsAndMappingEvents()
    {
        var db = new TempSqliteDatabase();
        await db.InitializeAsync();
        try
        {
            var originalPath = Path.Combine(_tempDir, "Original.wav");
            var movedDir = Path.Combine(_tempDir, "Subpasta");
            Directory.CreateDirectory(movedDir);
            var relocatedPath = Path.Combine(movedDir, "Renomeada.wav");
            TestWavGenerator.CreateSilentWav(originalPath, durationMs: 400);

            var trackRepo = new SqliteTrackRepository(db.ConnectionFactory);
            var setlistRepo = new SqliteSetlistRepository(db.ConnectionFactory);
            var importService = new TrackImportService(trackRepo, new TagLibAudioMetadataReader(), new Sha256FileHasher());
            var integrityService = new LibraryIntegrityService(trackRepo, new Sha256FileHasher());

            var track = await importService.ImportTrackAsync(originalPath);
            var setlist = await setlistRepo.AddAsync(new Setlist(Guid.NewGuid(), "Setlist Principal", DateTimeOffset.UtcNow));
            await setlistRepo.AddTrackAsync(setlist.Id, track.Id);

            // Inserir MappingEvent associado ao Track.Id para comprovar preservação
            var mappingId = Guid.NewGuid();
            await using (var conn = await db.ConnectionFactory.CreateOpenConnectionAsync())
            await using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = """
                    INSERT INTO MappingEvents (Id, TrackId, TimestampMs, ActionType, Bank, Position)
                    VALUES ($id, $trackId, 0, 0, 1, 1);
                    """;
                cmd.Parameters.AddWithValue("$id", mappingId.ToString());
                cmd.Parameters.AddWithValue("$trackId", track.Id.ToString());
                await cmd.ExecuteNonQueryAsync();
            }

            File.Move(originalPath, relocatedPath);
            await integrityService.VerifyLibraryAsync();
            Assert.True((await trackRepo.GetByIdAsync(track.Id))!.IsOffline);

            var relinked = await integrityService.RelinkTrackAsync(track.Id, relocatedPath);
            Assert.Equal(track.Id, relinked.Id);
            Assert.Equal(relocatedPath, relinked.FilePath);
            Assert.False(relinked.IsOffline);

            var setlistTracks = await setlistRepo.GetTracksAsync(setlist.Id);
            Assert.Single(setlistTracks);
            Assert.Equal(track.Id, setlistTracks[0].TrackId);

            await using (var conn = await db.ConnectionFactory.CreateOpenConnectionAsync())
            await using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT COUNT(*) FROM MappingEvents WHERE Id = $id AND TrackId = $trackId;";
                cmd.Parameters.AddWithValue("$id", mappingId.ToString());
                cmd.Parameters.AddWithValue("$trackId", track.Id.ToString());
                Assert.Equal(1, Convert.ToInt32(await cmd.ExecuteScalarAsync()));
            }
        }
        finally
        {
            await db.DisposeAsync();
        }
    }

    [Fact]
    public async Task RelinkTrackAsync_RejectsMissingUnsupportedAndConflictingFiles()
    {
        var db = new TempSqliteDatabase();
        await db.InitializeAsync();
        try
        {
            var wav1 = Path.Combine(_tempDir, "Track1.wav");
            var wav2 = Path.Combine(_tempDir, "Track2.wav");
            var wav2Copy = Path.Combine(_tempDir, "Track2Copy.wav");
            var txtFile = Path.Combine(_tempDir, "notas.txt");

            TestWavGenerator.CreateSilentWav(wav1, durationMs: 200);
            TestWavGenerator.CreateSilentWav(wav2, durationMs: 600);
            File.Copy(wav2, wav2Copy);
            await File.WriteAllTextAsync(txtFile, "texto");

            var trackRepo = new SqliteTrackRepository(db.ConnectionFactory);
            var importService = new TrackImportService(trackRepo, new TagLibAudioMetadataReader(), new Sha256FileHasher());
            var integrityService = new LibraryIntegrityService(trackRepo, new Sha256FileHasher());

            var track1 = await importService.ImportTrackAsync(wav1);
            var track2 = await importService.ImportTrackAsync(wav2);

            await Assert.ThrowsAsync<EntityNotFoundException>(
                () => integrityService.RelinkTrackAsync(Guid.NewGuid(), wav1));

            await Assert.ThrowsAsync<AudioFileAccessException>(
                () => integrityService.RelinkTrackAsync(track1.Id, Path.Combine(_tempDir, "inexistente.wav")));

            await Assert.ThrowsAsync<UnsupportedAudioFormatException>(
                () => integrityService.RelinkTrackAsync(track1.Id, txtFile));

            // Colisão por caminho de outra faixa
            await Assert.ThrowsAsync<DuplicateEntityException>(
                () => integrityService.RelinkTrackAsync(track1.Id, wav2));

            // Colisão por hash de outra faixa (arquivo copiado com outro nome)
            await Assert.ThrowsAsync<DuplicateEntityException>(
                () => integrityService.RelinkTrackAsync(track1.Id, wav2Copy));

            // Track2 permanece inalterada
            Assert.Equal(track2.FilePath, (await trackRepo.GetByIdAsync(track2.Id))!.FilePath);
        }
        finally
        {
            await db.DisposeAsync();
        }
    }

    [Fact]
    public async Task RemoveTrackAsync_RemovesFromLibraryAndSetlistsWithoutDeletingPhysicalFile()
    {
        var db = new TempSqliteDatabase();
        await db.InitializeAsync();
        try
        {
            var wavPath = Path.Combine(_tempDir, "KeepOnDisk.wav");
            TestWavGenerator.CreateSilentWav(wavPath, durationMs: 350);

            var trackRepo = new SqliteTrackRepository(db.ConnectionFactory);
            var setlistRepo = new SqliteSetlistRepository(db.ConnectionFactory);
            var importService = new TrackImportService(trackRepo, new TagLibAudioMetadataReader(), new Sha256FileHasher());
            var integrityService = new LibraryIntegrityService(trackRepo, new Sha256FileHasher());

            var track = await importService.ImportTrackAsync(wavPath);
            var setlist = await setlistRepo.AddAsync(new Setlist(Guid.NewGuid(), "Setlist Teste", DateTimeOffset.UtcNow));
            await setlistRepo.AddTrackAsync(setlist.Id, track.Id);

            await integrityService.RemoveTrackAsync(track.Id);

            Assert.Null(await trackRepo.GetByIdAsync(track.Id));
            Assert.Empty(await setlistRepo.GetTracksAsync(setlist.Id));
            Assert.True(File.Exists(wavPath));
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
