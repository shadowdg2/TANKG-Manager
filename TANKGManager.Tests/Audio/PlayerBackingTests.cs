using Moq;
using TANKGManager.Core.Localization;
using TANKGManager.Core.Models;
using TANKGManager.Core.Services;
using TANKGManager.Core.ViewModels;
using TANKGManager.Tests.Core;

namespace TANKGManager.Tests.Audio;

/// <summary>Fluxo da backing track no player (motor e banco simulados).</summary>
[Collection(LocalizationCollection.Name)] // textos e formato de número dependem do idioma
public sealed class PlayerBackingTests
{
    private readonly Mock<IAudioEngine> _engine = new();
    private readonly Mock<IBackingTrackService> _service = new();
    private readonly List<string> _calls = [];
    private readonly Track _song = new(Guid.NewGuid(), @"C:\Music\Song.mp3", "h", "Song", "Artist", "Album", 1, 200_000, false, DateTimeOffset.UtcNow);

    public PlayerBackingTests()
    {
        var engineHasBacking = false;
        _engine.SetupGet(e => e.HasBacking).Returns(() => engineHasBacking);
        _engine.Setup(e => e.LoadAsync(It.IsAny<Track>())).Callback(() => _calls.Add("load")).Returns(Task.CompletedTask);
        _engine.Setup(e => e.AttachBackingAsync(It.IsAny<BackingTrack>()))
            .Callback(() => { _calls.Add("attach"); engineHasBacking = true; })
            .Returns(Task.CompletedTask);
        _engine.Setup(e => e.DetachBacking()).Callback(() => { _calls.Add("detach"); engineHasBacking = false; });
        _engine.Setup(e => e.Play()).Callback(() => _calls.Add("play"));
        _service.Setup(s => s.SaveAsync(It.IsAny<BackingTrack>())).Returns(Task.CompletedTask);
    }

    private PlayerViewModel CreatePlayer() => new(_engine.Object, albumArtService: null, backingService: _service.Object);

    private BackingTrack GivenBacking(AudioSourceMode mode = AudioSourceMode.Backing, long offset = 0)
    {
        var backing = new BackingTrack(Guid.NewGuid(), _song.Id, @"C:\BT\Song (no guitar).m4a", offset, 1f, mode, false, DateTimeOffset.UtcNow);
        _service.Setup(s => s.GetForTrackAsync(_song.Id)).ReturnsAsync(backing);
        return backing;
    }

    [Fact]
    public async Task SongWithBacking_IsMixedBeforePlayStarts_InTheSavedMode()
    {
        var backing = GivenBacking(AudioSourceMode.Backing);
        using var player = CreatePlayer();

        await player.PlayTrackAsync(_song);

        Assert.Equal(["load", "attach", "play"], _calls);
        _engine.Verify(e => e.AttachBackingAsync(It.Is<BackingTrack>(b => b.Id == backing.Id)), Times.Once);
        Assert.True(player.HasBacking);
        Assert.True(player.IsBackingSelected);
        Assert.False(player.IsOriginalSelected);
        Assert.Equal("Song (no guitar).m4a", player.BackingFileName);
    }

    [Fact]
    public async Task GeneralSetting_DecidesTheStart_UnlessTheSongHasItsOwnChoice()
    {
        using var player = CreatePlayer();
        player.DefaultBackingMode = AudioSourceMode.Original;

        // Sem escolha própria: começa como nas Configurações.
        GivenBacking(AudioSourceMode.Backing);
        await player.PlayTrackAsync(_song);
        Assert.True(player.IsOriginalSelected);
        _engine.Verify(e => e.AttachBackingAsync(It.Is<BackingTrack>(b => b.PreferredMode == AudioSourceMode.Original)), Times.Once);

        // O usuário troca nesta música: a escolha fica salva só para ela.
        player.SelectAudioSourceCommand.Execute("Backing");
        _service.Verify(s => s.SaveAsync(It.Is<BackingTrack>(b => b.IsModeChosenByUser && b.PreferredMode == AudioSourceMode.Backing)), Times.Once);

        // Com escolha própria, a preferência geral não manda mais.
        var chosen = new BackingTrack(Guid.NewGuid(), _song.Id, @"C:\BT\chosen.mp3", 0, 1f, AudioSourceMode.Backing, false, DateTimeOffset.UtcNow, isModeChosenByUser: true);
        _service.Setup(s => s.GetForTrackAsync(_song.Id)).ReturnsAsync(chosen);
        await player.PlayTrackAsync(_song);
        Assert.True(player.IsBackingSelected);
    }

    [Fact]
    public async Task BackingVolume_GoesToTheEngineAndIsSaved()
    {
        GivenBacking();
        using var player = CreatePlayer();
        await player.PlayTrackAsync(_song);
        Assert.Equal(1f, player.BackingVolume);
        Assert.Equal(100, player.BackingVolumePercent);

        player.BackingVolume = 0.5f;

        _engine.VerifySet(e => e.BackingVolume = It.Is<float>(g => g > 0f && g < 0.5f), Times.Once); // curva perceptual
        _service.Verify(s => s.SaveAsync(It.Is<BackingTrack>(b => b.Volume < 0.5f && b.Volume > 0f)), Times.Once);
        Assert.Equal(50, player.BackingVolumePercent);
    }

    [Fact]
    public async Task BackingVolume_CanBoostUpTo150Percent_AndResetTo100()
    {
        GivenBacking();
        using var player = CreatePlayer();
        await player.PlayTrackAsync(_song);
        Assert.Equal(1.5f, player.BackingVolumeMaximum);

        player.BackingVolume = 1.5f;
        _engine.VerifySet(e => e.BackingVolume = 1.5f, Times.Once);
        _service.Verify(s => s.SaveAsync(It.Is<BackingTrack>(b => b.Volume == 1.5f)), Times.Once);
        Assert.Equal(150, player.BackingVolumePercent);

        player.BackingVolume = 9f; // além do limite: fica em 150%
        Assert.Equal(150, player.BackingVolumePercent);

        player.ResetBackingVolumeCommand.Execute(null);
        _engine.VerifySet(e => e.BackingVolume = 1f, Times.Once);
        Assert.Equal(100, player.BackingVolumePercent);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(0.03f)]
    [InlineData(0.5f)]
    [InlineData(1f)]
    [InlineData(1.25f)]
    [InlineData(1.5f)]
    public void BackingVolumeCurve_RoundTrips(float position)
    {
        var gain = PlayerViewModel.BackingPositionToGain(position);
        Assert.Equal(position, PlayerViewModel.BackingGainToPosition(gain), 0.0001f);
    }

    [Fact]
    public async Task SetlistChoice_DecidesTheStart_ForTheWholeQueue_UnlessTheSongHasItsOwnChoice()
    {
        var other = new Track(Guid.NewGuid(), @"C:\Music\Other.mp3", "h2", "Other", "Artist", "Album", 2, 200_000, false, DateTimeOffset.UtcNow);
        GivenBacking();
        _service.Setup(s => s.GetForTrackAsync(other.Id)).ReturnsAsync(
            new BackingTrack(Guid.NewGuid(), other.Id, @"C:\BT\Other.mp3", 0, 1f, AudioSourceMode.Backing, false, DateTimeOffset.UtcNow));
        using var player = CreatePlayer();
        player.DefaultBackingMode = AudioSourceMode.Backing;

        // Setlist em Original (Configurações em Backing).
        await player.PlayTrackAsync(_song, [_song, other], AudioSourceMode.Original);
        Assert.True(player.IsOriginalSelected);

        // Próxima música da mesma setlist: continua a escolha da setlist.
        await player.NextTrackAsync();
        Assert.Equal(other.Id, player.CurrentTrack!.Id);
        Assert.True(player.IsOriginalSelected);
        Assert.Equal(2, player.Queue.Count);

        // Voltar também.
        await player.PreviousTrackAsync();
        Assert.Equal(_song.Id, player.CurrentTrack!.Id);
        Assert.True(player.IsOriginalSelected);

        // A escolha da música vale mais que a da setlist.
        _service.Setup(s => s.GetForTrackAsync(_song.Id)).ReturnsAsync(
            new BackingTrack(Guid.NewGuid(), _song.Id, @"C:\BT\mine.mp3", 0, 1f, AudioSourceMode.Backing, false, DateTimeOffset.UtcNow, isModeChosenByUser: true));
        await player.PlayTrackAsync(_song, [_song, other], AudioSourceMode.Original);
        Assert.True(player.IsBackingSelected);

        // Outra fila (fora da setlist): volta a seguir as Configurações.
        await player.PlayTrackAsync(other, [other]);
        Assert.Null(player.QueueBackingStartMode);
        Assert.True(player.IsBackingSelected);
    }

    [Fact]
    public async Task SongWithoutBacking_PlaysOnlyTheOriginal()
    {
        _service.Setup(s => s.GetForTrackAsync(_song.Id)).ReturnsAsync((BackingTrack?)null);
        using var player = CreatePlayer();

        await player.PlayTrackAsync(_song);

        Assert.Equal(["load", "play"], _calls);
        Assert.False(player.HasBacking);
        Assert.False(player.IsOriginalSelected); // a chave nem aparece
    }

    [Fact]
    public async Task BackingThatFailsToOpen_FallsBackToTheOriginal_WithAMessage()
    {
        GivenBacking();
        _engine.Setup(e => e.AttachBackingAsync(It.IsAny<BackingTrack>())).ThrowsAsync(new InvalidOperationException("boom"));
        using var player = CreatePlayer();

        await player.PlayTrackAsync(_song);

        Assert.False(player.HasBacking);
        _engine.Verify(e => e.Play(), Times.Once);
        Assert.Equal(Loc.T("Player_BackingUnavailable", "boom"), player.StatusMessage);
    }

    [Fact]
    public async Task Switch_ChangesTheEngineInstantly_AndSavesTheChoiceForTheSong()
    {
        GivenBacking(AudioSourceMode.Backing);
        using var player = CreatePlayer();
        await player.PlayTrackAsync(_song);

        player.SelectAudioSourceCommand.Execute("Original");

        _engine.VerifySet(e => e.ActiveSource = AudioSourceMode.Original, Times.Once);
        Assert.True(player.IsOriginalSelected);
        _service.Verify(s => s.SaveAsync(It.Is<BackingTrack>(b => b.PreferredMode == AudioSourceMode.Original)), Times.Once);

        player.SelectAudioSourceCommand.Execute("Original"); // já está: não faz nada
        _service.Verify(s => s.SaveAsync(It.IsAny<BackingTrack>()), Times.Once);
    }

    [Fact]
    public async Task OffsetNudges_UpdateEngineAndAreSaved()
    {
        GivenBacking(offset: 0);
        using var player = CreatePlayer();
        await player.PlayTrackAsync(_song);

        player.NudgeBackingOffsetCommand.Execute("100");
        player.NudgeBackingOffsetCommand.Execute("100");
        player.NudgeBackingOffsetCommand.Execute("-10");

        Assert.Equal(190, player.BackingOffsetMs);
        _engine.VerifySet(e => e.BackingOffsetMs = 190, Times.Once);
        _service.Verify(s => s.SaveAsync(It.Is<BackingTrack>(b => b.OffsetMs == 190)), Times.Once);
        Assert.Equal("+0,190 s", player.BackingOffsetDisplay);

        player.NudgeBackingOffsetCommand.Execute("-1000");
        Assert.Equal("−0,810 s", player.BackingOffsetDisplay);

        player.ResetBackingOffsetCommand.Execute(null);
        Assert.Equal(0, player.BackingOffsetMs);
        Assert.Equal("0,000 s", player.BackingOffsetDisplay);

        // Limite de ±10 min.
        player.BackingOffsetMs = BackingTrack.MaxAbsOffsetMs + 5_000;
        Assert.Equal(BackingTrack.MaxAbsOffsetMs, player.BackingOffsetMs);
    }

    [Fact]
    public async Task ListenToBoth_GoesToTheEngine_AndResetsOnTheNextSong()
    {
        GivenBacking();
        using var player = CreatePlayer();
        await player.PlayTrackAsync(_song);

        player.ListenToBoth = true;
        _engine.VerifySet(e => e.ListenToBoth = true, Times.Once);

        await player.PlayTrackAsync(_song);
        Assert.False(player.ListenToBoth);
    }

    [Fact]
    public async Task ReloadBacking_AfterUnlink_DetachesFromTheCurrentSong()
    {
        GivenBacking();
        using var player = CreatePlayer();
        await player.PlayTrackAsync(_song);
        Assert.True(player.HasBacking);

        _service.Setup(s => s.GetForTrackAsync(_song.Id)).ReturnsAsync((BackingTrack?)null);
        await player.ReloadBackingAsync(Guid.NewGuid()); // outra música: ignora
        Assert.True(player.HasBacking);

        await player.ReloadBackingAsync(_song.Id);
        Assert.False(player.HasBacking);
        _engine.Verify(e => e.DetachBacking(), Times.Once);
    }

    [Fact]
    public void WithoutBacking_ControlsDoNothing()
    {
        using var player = CreatePlayer();

        player.NudgeBackingOffsetCommand.Execute("100");
        player.SelectAudioSourceCommand.Execute("Original");

        Assert.Equal(0, player.BackingOffsetMs);
        _engine.VerifySet(e => e.BackingOffsetMs = It.IsAny<long>(), Times.Never);
        _service.Verify(s => s.SaveAsync(It.IsAny<BackingTrack>()), Times.Never);
    }
}
