using TANKGManager.Core.Exceptions;
using TANKGManager.Core.Models;
using TANKGManager.Infrastructure.Persistence;

namespace TANKGManager.Tests.Persistence;

public sealed class SqliteTrackRepositoryTests : IClassFixture<TempSqliteDatabase>
{
    private readonly TempSqliteDatabase _db;

    public SqliteTrackRepositoryTests(TempSqliteDatabase db)
    {
        _db = db;
    }

    private static Track CreateSampleTrack(
        string? filePath = null,
        string? fileHash = null,
        string title = "Master of Puppets",
        string artist = "Metallica",
        string album = "Master of Puppets",
        int? trackNumber = 2,
        bool isOffline = false)
    {
        var id = Guid.NewGuid();
        return new Track(
            id: id,
            filePath: filePath ?? $@"C:\Music\{id:N}.mp3",
            fileHash: fileHash ?? $"hash-{id:N}",
            title: title,
            artist: artist,
            album: album,
            trackNumber: trackNumber,
            durationMs: 515_000,
            isOffline: isOffline,
            addedAt: DateTimeOffset.UtcNow);
    }

    [Fact]
    public async Task AddAndRetrieveTrack_PersistsAcrossConnections()
    {
        var db = new TempSqliteDatabase();
        await db.InitializeAsync();
        try
        {
            var track = CreateSampleTrack(filePath: @"C:\Music\PersistTest.flac", fileHash: "hash-persist-001");
            var repo1 = new SqliteTrackRepository(db.ConnectionFactory);
            await repo1.AddAsync(track);

            // Reabre nova instância apontando para o mesmo arquivo SQLite
            var reopenedFactory = SqliteConnectionFactory.FromFilePath(db.DatabaseFilePath);
            var repo2 = new SqliteTrackRepository(reopenedFactory);

            var loadedById = await repo2.GetByIdAsync(track.Id);
            var loadedByPath = await repo2.GetByFilePathAsync(@"c:\music\persisttest.flac");
            var loadedByHash = await repo2.GetByFileHashAsync("hash-persist-001");

            Assert.NotNull(loadedById);
            Assert.NotNull(loadedByPath);
            Assert.NotNull(loadedByHash);
            Assert.Equal(track.Title, loadedById!.Title);
            Assert.Equal(track.Artist, loadedById.Artist);
            Assert.Equal(track.Album, loadedById.Album);
            Assert.Equal(track.TrackNumber, loadedById.TrackNumber);
            Assert.Equal(track.DurationMs, loadedById.DurationMs);
            Assert.False(loadedById.IsOffline);
        }
        finally
        {
            await db.DisposeAsync();
        }
    }

    [Fact]
    public async Task AddAsync_RejectsDuplicateFilePathOrHash()
    {
        var repo = new SqliteTrackRepository(_db.ConnectionFactory);
        var original = CreateSampleTrack(
            filePath: @"C:\Music\DuplicateCheck.mp3",
            fileHash: "unique-hash-123");
        await repo.AddAsync(original);

        var samePathCaseDiff = CreateSampleTrack(
            filePath: @"c:\music\duplicatecheck.mp3",
            fileHash: "another-hash-456");

        var sameHashDiffPath = CreateSampleTrack(
            filePath: @"C:\Music\CopyOfDuplicate.mp3",
            fileHash: "unique-hash-123");

        await Assert.ThrowsAsync<DuplicateEntityException>(() => repo.AddAsync(samePathCaseDiff));
        await Assert.ThrowsAsync<DuplicateEntityException>(() => repo.AddAsync(sameHashDiffPath));
    }

    [Fact]
    public async Task UpdateAsync_UpdatesOfflineStateAndThrowsWhenMissing()
    {
        var repo = new SqliteTrackRepository(_db.ConnectionFactory);
        var track = CreateSampleTrack();
        await repo.AddAsync(track);

        var updated = new Track(
            track.Id,
            @"C:\Music\Relocated\Song.mp3",
            track.FileHash,
            track.Title,
            track.Artist,
            track.Album,
            track.TrackNumber,
            track.DurationMs,
            isOffline: true,
            track.AddedAt);

        await repo.UpdateAsync(updated);
        var reloaded = await repo.GetByIdAsync(track.Id);
        Assert.NotNull(reloaded);
        Assert.True(reloaded!.IsOffline);
        Assert.Equal(@"C:\Music\Relocated\Song.mp3", reloaded.FilePath);

        var missing = CreateSampleTrack();
        await Assert.ThrowsAsync<EntityNotFoundException>(() => repo.UpdateAsync(missing));
    }

    [Fact]
    public void TrackConstructor_RejectsInvalidData()
    {
        Assert.Throws<ArgumentException>(() => new Track(Guid.Empty, "a.mp3", "h", "T", "A", "Al", 1, 1000, false, DateTimeOffset.UtcNow));
        Assert.Throws<ArgumentException>(() => new Track(Guid.NewGuid(), "", "h", "T", "A", "Al", 1, 1000, false, DateTimeOffset.UtcNow));
        Assert.Throws<ArgumentException>(() => new Track(Guid.NewGuid(), "a.mp3", "", "T", "A", "Al", 1, 1000, false, DateTimeOffset.UtcNow));
        Assert.Throws<ArgumentException>(() => new Track(Guid.NewGuid(), "a.mp3", "h", "", "A", "Al", 1, 1000, false, DateTimeOffset.UtcNow));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Track(Guid.NewGuid(), "a.mp3", "h", "T", "A", "Al", 0, 1000, false, DateTimeOffset.UtcNow));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Track(Guid.NewGuid(), "a.mp3", "h", "T", "A", "Al", 1, -1, false, DateTimeOffset.UtcNow));
    }

    [Fact]
    public async Task Tuning_RoundTrips_UpdatesAndSetsForSeveralTracks()
    {
        var repo = new SqliteTrackRepository(_db.ConnectionFactory);
        var a = await repo.AddAsync(CreateSampleTrack().WithTuning("Drop D"));
        var b = await repo.AddAsync(CreateSampleTrack());
        var c = await repo.AddAsync(CreateSampleTrack());

        Assert.Equal("Drop D", (await repo.GetByIdAsync(a.Id))!.Tuning);
        Assert.Null((await repo.GetByIdAsync(b.Id))!.Tuning);

        // UpdateAsync grava a afinação junto com o resto.
        await repo.UpdateAsync((await repo.GetByIdAsync(b.Id))!.WithTuning("E Standard"));
        Assert.Equal("E Standard", (await repo.GetByIdAsync(b.Id))!.Tuning);

        // Várias de uma vez (álbum); id inexistente é ignorado.
        await repo.SetTuningAsync([a.Id, c.Id, Guid.NewGuid()], "drop c#");
        Assert.Equal("Drop C#", (await repo.GetByIdAsync(a.Id))!.Tuning);
        Assert.Equal("Drop C#", (await repo.GetByIdAsync(c.Id))!.Tuning);
        Assert.Equal("E Standard", (await repo.GetByIdAsync(b.Id))!.Tuning);

        await repo.SetTuningAsync([a.Id], null);
        Assert.Null((await repo.GetByIdAsync(a.Id))!.Tuning);
        await repo.SetTuningAsync([], "Drop D"); // nada a fazer
    }

    [Fact]
    public async Task Bpm_RoundTrips_AndSetBpmAsyncUpdatesOneTrack()
    {
        var repo = new SqliteTrackRepository(_db.ConnectionFactory);
        var a = await repo.AddAsync(CreateSampleTrack().WithBpm(128.5, CountInMode.Always));
        var b = await repo.AddAsync(CreateSampleTrack());

        var loaded = (await repo.GetByIdAsync(a.Id))!;
        Assert.Equal((128.5, CountInMode.Always), (loaded.Bpm, loaded.CountInMode));
        Assert.Equal((null, CountInMode.FollowGeneral), ((await repo.GetByIdAsync(b.Id))!.Bpm, (await repo.GetByIdAsync(b.Id))!.CountInMode));

        await repo.SetBpmAsync(b.Id, 90, CountInMode.Never);
        Assert.Equal(90.0, (await repo.GetByIdAsync(b.Id))!.Bpm);
        Assert.Equal(CountInMode.Never, (await repo.GetByIdAsync(b.Id))!.CountInMode);
        Assert.Equal(128.5, (await repo.GetByIdAsync(a.Id))!.Bpm); // a outra não muda

        await repo.SetBpmAsync(a.Id, null, CountInMode.FollowGeneral);
        Assert.Null((await repo.GetByIdAsync(a.Id))!.Bpm);

        // UpdateAsync (ex.: reimportar) mantém o BPM.
        await repo.UpdateAsync((await repo.GetByIdAsync(b.Id))!.WithTuning("Drop D"));
        Assert.Equal(90.0, (await repo.GetByIdAsync(b.Id))!.Bpm);

        await Assert.ThrowsAsync<EntityNotFoundException>(() => repo.SetBpmAsync(Guid.NewGuid(), 100, CountInMode.FollowGeneral));
    }
}
