using Moq;
using TANKGManager.Core.Models;
using TANKGManager.Core.Services;
using TANKGManager.Core.ViewModels;
using TANKGManager.Tests.Core;

namespace TANKGManager.Tests.Audio;

/// <summary>Atalhos de mídia do teclado (8A).</summary>
[Collection(LocalizationCollection.Name)]
public sealed class MediaShortcutTests
{
    private readonly Mock<IAudioEngine> _engine = new();

    private PlayerViewModel CreatePlayer() => new(_engine.Object, albumArtService: null);

    [Fact]
    public void Volume_GoesUpAndDownInStepsOf5Percent_WithinLimits()
    {
        using var player = CreatePlayer();
        player.Volume = 0.52f;

        Assert.True(player.ExecuteShortcut(MediaShortcut.VolumeUp));
        Assert.Equal(55, player.VolumePercent);
        player.ExecuteShortcut(MediaShortcut.VolumeDown);
        player.ExecuteShortcut(MediaShortcut.VolumeDown);
        Assert.Equal(45, player.VolumePercent);

        player.Volume = 0.98f;
        player.ExecuteShortcut(MediaShortcut.VolumeUp);
        Assert.Equal(100, player.VolumePercent);
        player.Volume = 0.02f;
        player.ExecuteShortcut(MediaShortcut.VolumeDown);
        Assert.Equal(0, player.VolumePercent);
    }

    [Fact]
    public void PlaybackShortcuts_DoNothing_WithoutASong()
    {
        using var player = CreatePlayer();
        player.ExecuteShortcut(MediaShortcut.PlayPause);
        player.ExecuteShortcut(MediaShortcut.Next);
        player.ExecuteShortcut(MediaShortcut.Previous);
        _engine.Verify(e => e.Play(), Times.Never);
        _engine.Verify(e => e.LoadAsync(It.IsAny<Track>()), Times.Never);
    }

    [Fact]
    public async Task Space_PausesAndResumes_TheCurrentSong()
    {
        _engine.Setup(e => e.LoadAsync(It.IsAny<Track>())).Returns(Task.CompletedTask);
        _engine.SetupGet(e => e.State).Returns(PlaybackState.Playing);
        using var player = CreatePlayer();
        await player.PlayTrackAsync(new Track(Guid.NewGuid(), @"C:\M\a.mp3", "h", "A", "B", "C", 1, 100_000, false, DateTimeOffset.UtcNow));
        _engine.Invocations.Clear();

        Assert.True(player.ExecuteShortcut(MediaShortcut.PlayPause));
        await Task.Yield();
        Assert.True(player.ExecuteShortcut(MediaShortcut.PlayPause));
        await Task.Yield();

        _engine.Verify(e => e.Pause(), Times.Once);
        _engine.Verify(e => e.Play(), Times.Once);
    }
}
