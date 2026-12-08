using TANKGManager.Core.Exceptions;
using TANKGManager.Core.Models;
using TANKGManager.Infrastructure.Library;
using TANKGManager.Infrastructure.Persistence;
using TANKGManager.Tests.Persistence;

namespace TANKGManager.Tests.Library;

public sealed class BackingTrackServiceTests : IAsyncLifetime
{
    private readonly TempSqliteDatabase _db = new();
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"tankg_bts_{Guid.NewGuid():N}");
    private SqliteBackingTrackRepository _repo = null!;
    private BackingTrackService _service = null!;
    private Track _song = null!;

    public async Task InitializeAsync()
    {
        Directory.CreateDirectory(_dir);
        await _db.InitializeAsync();
        var trackRepo = new SqliteTrackRepository(_db.ConnectionFactory);
        _repo = new SqliteBackingTrackRepository(_db.ConnectionFactory);
        _service = new BackingTrackService(_repo, trackRepo);
        _song = await trackRepo.AddAsync(new Track(Guid.NewGuid(), @"C:\Music\Song.mp3", "h", "Song", "A", "B", 1, 1_000, false, DateTimeOffset.UtcNow));
    }

    public async Task DisposeAsync()
    {
        await _db.DisposeAsync();
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private string NewFile(string name)
    {
        var path = Path.Combine(_dir, name);
        File.WriteAllText(path, "audio");
        return path;
    }

    [Fact]
    public async Task Link_CreatesBackingWithDefaults()
    {
        var file = NewFile("bt.m4a");

        var backing = await _service.LinkAsync(_song.Id, file);

        Assert.Equal(file, backing.FilePath);
        Assert.Equal(0, backing.OffsetMs);
        Assert.Equal(AudioSourceMode.Backing, backing.PreferredMode);
        Assert.Equal(backing.Id, (await _service.GetForTrackAsync(_song.Id))!.Id);
        Assert.True((await _service.GetAllByTrackAsync()).ContainsKey(_song.Id));
    }

    [Fact]
    public async Task Link_AnotherFile_ReplacesAndResetsOffset_ButKeepsModeAndVolume()
    {
        var first = await _service.LinkAsync(_song.Id, NewFile("a.mp3"));
        await _service.SaveAsync(first.WithOffset(1_500).WithVolume(0.6f).WithPreferredMode(AudioSourceMode.Original));

        var second = await _service.LinkAsync(_song.Id, NewFile("b.mp3"));

        Assert.Equal(first.Id, second.Id);                // continua sendo uma backing por música
        Assert.Single(await _repo.GetByTrackIdAsync(_song.Id));
        Assert.EndsWith("b.mp3", second.FilePath);
        Assert.Equal(0, second.OffsetMs);
        Assert.Equal(0.6f, second.Volume);
        Assert.Equal(AudioSourceMode.Original, second.PreferredMode);
    }

    [Fact]
    public async Task Link_WhenCurrentFileIsOffline_RelocatesKeepingTheOffset()
    {
        var first = await _service.LinkAsync(_song.Id, NewFile("old.mp3"));
        await _service.SaveAsync(first.WithOffset(-2_340));
        // A verificação de integridade marcou offline (o Save do player não mexe nessa marca).
        await _repo.UpdateAsync((await _repo.GetByIdAsync(first.Id))!.WithOffline(true));

        var relocated = await _service.LinkAsync(_song.Id, NewFile("moved.mp3"));

        Assert.Equal(-2_340, relocated.OffsetMs);
        Assert.False(relocated.IsOffline);
        Assert.EndsWith("moved.mp3", relocated.FilePath);
    }

    [Fact]
    public async Task Relocate_KeepsTheOffset_EvenBeforeTheIntegrityCheckRuns()
    {
        // O arquivo some do disco, mas a verificação de integridade ainda não rodou
        // (no banco ele continua "online"). Mesmo assim é uma relocalização.
        var oldFile = NewFile("faint.mp3");
        var first = await _service.LinkAsync(_song.Id, oldFile);
        await _service.SaveAsync(first.WithOffset(430));
        var renamed = Path.Combine(_dir, "faint (renamed).mp3");
        File.Move(oldFile, renamed);

        // O menu já enxerga o arquivo como offline (para mostrar "Relocalizar").
        Assert.True((await _service.GetForTrackAsync(_song.Id))!.IsOffline);

        var relocated = await _service.LinkAsync(_song.Id, renamed);
        Assert.Equal(430, relocated.OffsetMs);
        Assert.False(relocated.IsOffline);
    }

    [Fact]
    public async Task Relocate_KeepsTheOffset_WhenTheMenuIsOpenedBeforeTheFileDisappears()
    {
        var oldFile = NewFile("numb.mp3");
        var first = await _service.LinkAsync(_song.Id, oldFile);
        await _service.SaveAsync(first.WithOffset(-75));
        File.Delete(oldFile);

        var relocated = await _service.LinkAsync(_song.Id, NewFile("numb-new.mp3"));
        Assert.Equal(-75, relocated.OffsetMs);
    }

    [Fact]
    public async Task Save_FromAStaleCopy_DoesNotUndoARelocationOrTheOfflineState()
    {
        var file = NewFile("a.mp3");
        var stale = await _service.LinkAsync(_song.Id, file); // cópia que o player guardaria
        var moved = NewFile("moved.mp3");
        await _service.LinkAsync(_song.Id, moved);            // trocado em outro lugar

        await _service.SaveAsync(stale.WithOffset(250).WithVolume(0.5f).WithPreferredMode(AudioSourceMode.Original));

        var stored = (await _repo.GetByTrackIdAsync(_song.Id)).Single();
        Assert.Equal(moved, stored.FilePath);                 // arquivo não voltou ao antigo
        Assert.Equal(250, stored.OffsetMs);
        Assert.Equal(0.5f, stored.Volume);
        Assert.True(stored.IsModeChosenByUser);

        await _service.UnlinkAsync(_song.Id);
        await _service.SaveAsync(stale);                      // vínculo removido: nada acontece
        Assert.Empty(await _repo.GetByTrackIdAsync(_song.Id));
    }

    [Fact]
    public async Task Link_SameFileAgain_KeepsTheOffset()
    {
        var file = NewFile("same.mp3");
        var first = await _service.LinkAsync(_song.Id, file);
        await _service.SaveAsync(first.WithOffset(700));

        Assert.Equal(700, (await _service.LinkAsync(_song.Id, file)).OffsetMs);
    }

    [Fact]
    public async Task Link_RejectsWebmUnknownSongAndMissingFile()
    {
        await Assert.ThrowsAsync<UnsupportedAudioFormatException>(() => _service.LinkAsync(_song.Id, NewFile("yt.webm")));
        await Assert.ThrowsAsync<UnsupportedAudioFormatException>(() => _service.LinkAsync(_song.Id, NewFile("yt.opus")));
        await Assert.ThrowsAsync<AudioFileAccessException>(() => _service.LinkAsync(_song.Id, Path.Combine(_dir, "none.mp3")));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => _service.LinkAsync(Guid.NewGuid(), NewFile("x.mp3")));
        Assert.Null(await _service.GetForTrackAsync(_song.Id));
    }

    [Fact]
    public async Task Unlink_RemovesTheLink_FileStaysOnDisk()
    {
        var file = NewFile("keep.mp3");
        await _service.LinkAsync(_song.Id, file);

        await _service.UnlinkAsync(_song.Id);

        Assert.Null(await _service.GetForTrackAsync(_song.Id));
        Assert.True(File.Exists(file));
        await _service.UnlinkAsync(_song.Id); // sem backing: não faz nada
    }
}
