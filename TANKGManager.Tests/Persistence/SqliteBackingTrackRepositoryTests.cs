using System.Globalization;
using TANKGManager.Core.Exceptions;
using TANKGManager.Core.Models;
using TANKGManager.Infrastructure.Persistence;

namespace TANKGManager.Tests.Persistence;

public sealed class SqliteBackingTrackRepositoryTests : IAsyncLifetime
{
    private readonly TempSqliteDatabase _db = new();
    private SqliteTrackRepository _trackRepo = null!;
    private SqliteBackingTrackRepository _repo = null!;
    private Track _song = null!;

    public async Task InitializeAsync()
    {
        await _db.InitializeAsync();
        _trackRepo = new SqliteTrackRepository(_db.ConnectionFactory);
        _repo = new SqliteBackingTrackRepository(_db.ConnectionFactory);
        _song = await _trackRepo.AddAsync(NewSong("Song"));
    }

    public Task DisposeAsync() => _db.DisposeAsync();

    [Fact]
    public async Task AddAndGet_RoundTripsEveryField()
    {
        var addedAt = DateTimeOffset.Parse("2026-12-07T21:15:30.1234567-03:00", CultureInfo.InvariantCulture);
        var backing = new BackingTrack(Guid.NewGuid(), _song.Id, @"C:\BT\Song (no guitar).m4a",
            offsetMs: -1_250, volume: 0.8f, AudioSourceMode.Original, isOffline: true, addedAt);

        await _repo.AddAsync(backing);
        var loaded = await _repo.GetByIdAsync(backing.Id);

        Assert.NotNull(loaded);
        Assert.Equal(backing.TrackId, loaded!.TrackId);
        Assert.Equal(backing.FilePath, loaded.FilePath);
        Assert.Equal(-1_250, loaded.OffsetMs);
        Assert.Equal(0.8f, loaded.Volume);
        Assert.Equal(AudioSourceMode.Original, loaded.PreferredMode);
        Assert.True(loaded.IsOffline);
        Assert.Equal(addedAt, loaded.AddedAt);

        Assert.Null(await _repo.GetByIdAsync(Guid.NewGuid()));
        Assert.False(loaded.IsModeChosenByUser);

        await _repo.UpdateAsync(loaded.WithPreferredMode(AudioSourceMode.Backing));
        var chosen = (await _repo.GetByIdAsync(backing.Id))!;
        Assert.True(chosen.IsModeChosenByUser);
        Assert.Equal(AudioSourceMode.Backing, chosen.PreferredMode);
    }

    [Fact]
    public async Task Update_ChangesOffsetVolumeModeAndFile()
    {
        var backing = await _repo.AddAsync(BackingTrack.CreateNew(_song.Id, @"C:\BT\a.mp3", DateTimeOffset.UtcNow));

        var changed = backing.WithOffset(3_010).WithVolume(0.5f).WithPreferredMode(AudioSourceMode.Original).WithFilePath(@"D:\Novo\b.flac");
        await _repo.UpdateAsync(changed);

        var loaded = (await _repo.GetByIdAsync(backing.Id))!;
        Assert.Equal(3_010, loaded.OffsetMs);
        Assert.Equal(0.5f, loaded.Volume);
        Assert.Equal(AudioSourceMode.Original, loaded.PreferredMode);
        Assert.Equal(@"D:\Novo\b.flac", loaded.FilePath);
        Assert.Equal(backing.AddedAt, loaded.AddedAt);
    }

    [Fact]
    public async Task Update_UnknownId_ThrowsNotFound()
    {
        var ghost = BackingTrack.CreateNew(_song.Id, @"C:\BT\ghost.mp3", DateTimeOffset.UtcNow);
        await Assert.ThrowsAsync<EntityNotFoundException>(() => _repo.UpdateAsync(ghost));
    }

    [Fact]
    public async Task AcceptsSeveralBackingsPerSong_OrderedByAddedAt()
    {
        var t0 = DateTimeOffset.UtcNow;
        var second = await _repo.AddAsync(BackingTrack.CreateNew(_song.Id, @"C:\BT\2.mp3", t0.AddMinutes(1)));
        var first = await _repo.AddAsync(BackingTrack.CreateNew(_song.Id, @"C:\BT\1.mp3", t0));

        var list = await _repo.GetByTrackIdAsync(_song.Id);
        Assert.Equal([first.Id, second.Id], list.Select(b => b.Id));

        Assert.Empty(await _repo.GetByTrackIdAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task SameFileTwiceForSameSong_IsDuplicate_ButAllowedForAnotherSong()
    {
        await _repo.AddAsync(BackingTrack.CreateNew(_song.Id, @"C:\BT\Same.mp3", DateTimeOffset.UtcNow));

        // Mesmo caminho com outra caixa de letras: no Windows é o mesmo arquivo.
        await Assert.ThrowsAsync<DuplicateEntityException>(
            () => _repo.AddAsync(BackingTrack.CreateNew(_song.Id, @"c:\bt\same.MP3", DateTimeOffset.UtcNow)));

        var other = await _trackRepo.AddAsync(NewSong("Other"));
        await _repo.AddAsync(BackingTrack.CreateNew(other.Id, @"C:\BT\Same.mp3", DateTimeOffset.UtcNow));
        Assert.Equal(2, (await _repo.GetAllAsync()).Count);
    }

    [Fact]
    public async Task Add_ForUnknownSong_ThrowsNotFound()
    {
        await Assert.ThrowsAsync<EntityNotFoundException>(
            () => _repo.AddAsync(BackingTrack.CreateNew(Guid.NewGuid(), @"C:\BT\x.mp3", DateTimeOffset.UtcNow)));
    }

    [Fact]
    public async Task Delete_RemovesOnlyTheLink_FileStaysOnDisk()
    {
        var file = Path.Combine(Path.GetTempPath(), $"tankg_bt_{Guid.NewGuid():N}.mp3");
        await File.WriteAllTextAsync(file, "fake");
        try
        {
            var backing = await _repo.AddAsync(BackingTrack.CreateNew(_song.Id, file, DateTimeOffset.UtcNow));

            await _repo.DeleteAsync(backing.Id);

            Assert.Null(await _repo.GetByIdAsync(backing.Id));
            Assert.NotNull(await _trackRepo.GetByIdAsync(_song.Id));
            Assert.True(File.Exists(file));
        }
        finally
        {
            File.Delete(file);
        }
    }

    private static Track NewSong(string title) =>
        new(Guid.NewGuid(), $@"C:\Music\{title}.mp3", $"hash-{title}", title, "Artist", "Album", 1, 180_000, false, DateTimeOffset.UtcNow);
}
