using TANKGManager.Core.Models;

namespace TANKGManager.Tests.Core;

public sealed class BackingTrackModelTests
{
    private static readonly Guid SongId = Guid.NewGuid();

    [Fact]
    public void CreateNew_StartsInBackingMode_WithNoOffsetAndFullVolume()
    {
        var backing = BackingTrack.CreateNew(SongId, "  C:\\BT\\song.m4a  ", DateTimeOffset.UtcNow);

        Assert.NotEqual(Guid.Empty, backing.Id);
        Assert.Equal(SongId, backing.TrackId);
        Assert.Equal(@"C:\BT\song.m4a", backing.FilePath);
        Assert.Equal(0, backing.OffsetMs);
        Assert.Equal(1f, backing.Volume);
        Assert.Equal(AudioSourceMode.Backing, backing.PreferredMode);
        Assert.False(backing.IsOffline);
    }

    [Fact]
    public void WithMethods_ChangeOnlyTheirField()
    {
        var original = new BackingTrack(Guid.NewGuid(), SongId, @"C:\a.mp3", 100, 0.7f, AudioSourceMode.Backing, true, DateTimeOffset.UtcNow);

        var moved = original.WithOffset(-500);
        Assert.Equal(-500, moved.OffsetMs);
        Assert.Equal(original.Id, moved.Id);
        Assert.Equal(original.Volume, moved.Volume);
        Assert.True(moved.IsOffline);

        Assert.Equal(0.2f, original.WithVolume(0.2f).Volume);
        Assert.Equal(AudioSourceMode.Original, original.WithPreferredMode(AudioSourceMode.Original).PreferredMode);
        Assert.False(original.WithOffline(false).IsOffline);

        // Trocar o arquivo mantém offset/volume/modo e volta a ficar online.
        var relinked = original.WithFilePath(@"D:\b.mp3");
        Assert.Equal(@"D:\b.mp3", relinked.FilePath);
        Assert.Equal(100, relinked.OffsetMs);
        Assert.Equal(0.7f, relinked.Volume);
        Assert.False(relinked.IsOffline);
    }

    [Fact]
    public void ModeChoice_NewLinksFollowTheGeneralSetting_UntilTheUserSwitches()
    {
        var fresh = BackingTrack.CreateNew(SongId, "a.mp3", DateTimeOffset.UtcNow);
        Assert.False(fresh.IsModeChosenByUser);
        Assert.Equal(AudioSourceMode.Original, fresh.EffectiveMode(AudioSourceMode.Original));
        Assert.Equal(AudioSourceMode.Backing, fresh.EffectiveMode(AudioSourceMode.Backing));

        // Cópia para tocar: modo resolvido, mas sem virar escolha do usuário.
        var playback = fresh.ForPlayback(AudioSourceMode.Original);
        Assert.Equal(AudioSourceMode.Original, playback.PreferredMode);
        Assert.False(playback.IsModeChosenByUser);

        // O usuário trocou nesta música: vale para ela, qualquer que seja a preferência geral.
        var chosen = playback.WithPreferredMode(AudioSourceMode.Backing);
        Assert.True(chosen.IsModeChosenByUser);
        Assert.Equal(AudioSourceMode.Backing, chosen.EffectiveMode(AudioSourceMode.Original));

        // Os outros ajustes preservam a escolha.
        Assert.True(chosen.WithOffset(10).WithVolume(0.5f).WithOffline(true).WithFilePath("b.mp3").IsModeChosenByUser);
    }

    [Fact]
    public void Volume_AcceptsBoostUpTo150Percent()
    {
        var backing = new BackingTrack(Guid.NewGuid(), SongId, "a.mp3", 0, 1.5f, AudioSourceMode.Backing, false, DateTimeOffset.UtcNow);
        Assert.Equal(1.5f, backing.Volume);
        Assert.Equal(1.2f, backing.WithVolume(1.2f).Volume);
    }

    [Fact]
    public void Setlist_KeepsItsBackingStartChoice_WhenRenamed()
    {
        var setlist = new Setlist(Guid.NewGuid(), "Show", DateTimeOffset.UtcNow);
        Assert.Null(setlist.BackingStartMode); // segue as Configurações

        var withChoice = setlist.WithBackingStartMode(AudioSourceMode.Original);
        var renamed = withChoice.WithName("  Show 2  ");
        Assert.Equal("Show 2", renamed.Name);
        Assert.Equal(AudioSourceMode.Original, renamed.BackingStartMode);
        Assert.Equal(setlist.Id, renamed.Id);
        Assert.Throws<ArgumentOutOfRangeException>(() => setlist.WithBackingStartMode((AudioSourceMode)9));
    }

    [Theory]
    [InlineData(BackingTrack.MaxAbsOffsetMs)]
    [InlineData(-BackingTrack.MaxAbsOffsetMs)]
    [InlineData(0)]
    public void Offset_AcceptsLimits(long offset)
    {
        var backing = new BackingTrack(Guid.NewGuid(), SongId, "a.mp3", offset, 1f, AudioSourceMode.Backing, false, DateTimeOffset.UtcNow);
        Assert.Equal(offset, backing.OffsetMs);
    }

    [Fact]
    public void Constructor_RejectsInvalidValues()
    {
        var now = DateTimeOffset.UtcNow;
        Assert.Throws<ArgumentException>(() => new BackingTrack(Guid.Empty, SongId, "a.mp3", 0, 1f, AudioSourceMode.Backing, false, now));
        Assert.Throws<ArgumentException>(() => new BackingTrack(Guid.NewGuid(), Guid.Empty, "a.mp3", 0, 1f, AudioSourceMode.Backing, false, now));
        Assert.Throws<ArgumentException>(() => new BackingTrack(Guid.NewGuid(), SongId, " ", 0, 1f, AudioSourceMode.Backing, false, now));
        Assert.Throws<ArgumentOutOfRangeException>(() => new BackingTrack(Guid.NewGuid(), SongId, "a.mp3", BackingTrack.MaxAbsOffsetMs + 1, 1f, AudioSourceMode.Backing, false, now));
        Assert.Throws<ArgumentOutOfRangeException>(() => new BackingTrack(Guid.NewGuid(), SongId, "a.mp3", -BackingTrack.MaxAbsOffsetMs - 1, 1f, AudioSourceMode.Backing, false, now));
        Assert.Throws<ArgumentOutOfRangeException>(() => new BackingTrack(Guid.NewGuid(), SongId, "a.mp3", 0, 1.51f, AudioSourceMode.Backing, false, now));
        Assert.Throws<ArgumentOutOfRangeException>(() => new BackingTrack(Guid.NewGuid(), SongId, "a.mp3", 0, -0.01f, AudioSourceMode.Backing, false, now));
        Assert.Throws<ArgumentOutOfRangeException>(() => new BackingTrack(Guid.NewGuid(), SongId, "a.mp3", 0, float.NaN, AudioSourceMode.Backing, false, now));
        Assert.Throws<ArgumentOutOfRangeException>(() => new BackingTrack(Guid.NewGuid(), SongId, "a.mp3", 0, 1f, (AudioSourceMode)7, false, now));
    }

    [Theory]
    [InlineData("a.mp3", true, true, false)]
    [InlineData("a.WAV", true, true, false)]
    [InlineData("a.flac", true, true, false)]
    [InlineData("a.m4a", false, true, false)]   // m4a: só para backing
    [InlineData("a.webm", false, false, true)]  // webm/opus: pedir conversão
    [InlineData("a.OPUS", false, false, true)]
    [InlineData("a.txt", false, false, false)]
    [InlineData("", false, false, false)]
    public void SupportedFormats_LibraryVsBacking(string path, bool library, bool backing, bool needsConversion)
    {
        Assert.Equal(library, SupportedAudioFormats.IsSupported(path));
        Assert.Equal(backing, SupportedAudioFormats.IsSupportedForBacking(path));
        Assert.Equal(needsConversion, SupportedAudioFormats.RequiresConversion(path));
    }
}
