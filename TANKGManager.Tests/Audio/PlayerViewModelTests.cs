using TANKGManager.Core.Models;
using TANKGManager.Core.Services;
using TANKGManager.Core.ViewModels;
using Xunit;
using Moq;

namespace TANKGManager.Tests.Audio;

public sealed class PlayerViewModelTests
{
    private readonly Mock<IAudioEngine> _mockAudioEngine;
    private readonly PlayerViewModel _sut;

    public PlayerViewModelTests()
    {
        _mockAudioEngine = new Mock<IAudioEngine>();
        _sut = new PlayerViewModel(_mockAudioEngine.Object);
    }

    [Fact]
    public async Task PlayTrackAsync_LoadsAndPlaysValidTrack()
    {
        // Arrange
        var track = new Track(Guid.NewGuid(), "path/test.mp3", "hash", "Title", "Artist", "Album", 1, 300000, false, DateTimeOffset.UtcNow);
        _mockAudioEngine.Setup(e => e.TotalDurationMs).Returns(300000);

        // Act
        await _sut.PlayTrackAsync(track);

        // Assert
        _mockAudioEngine.Verify(e => e.LoadAsync(track), Times.Once);
        _mockAudioEngine.Verify(e => e.Play(), Times.Once);
        Assert.True(_sut.HasTrack);
        Assert.Equal("Title", _sut.Title);
    }

    [Fact]
    public async Task PlayTrackAsync_DoesNotPlayOfflineTrack()
    {
        // Arrange
        var track = new Track(Guid.NewGuid(), "path/test.mp3", "hash", "Title", "Artist", "Album", 1, 300000, true, DateTimeOffset.UtcNow);

        // Act
        await _sut.PlayTrackAsync(track);

        // Assert
        _mockAudioEngine.Verify(e => e.LoadAsync(It.IsAny<Track>()), Times.Never);
        _mockAudioEngine.Verify(e => e.Play(), Times.Never);
    }

    [Fact]
    public async Task NextTrackAsync_PlaysNextValidTrackInQueue()
    {
        // Arrange
        var t1 = new Track(Guid.NewGuid(), "p1", "h1", "T1", "A1", "Alb", 1, 100, false, DateTimeOffset.UtcNow);
        var t2 = new Track(Guid.NewGuid(), "p2", "h2", "T2", "A2", "Alb", 2, 200, false, DateTimeOffset.UtcNow);
        await _sut.PlayTrackAsync(t1, new[] { t1, t2 });

        // Act
        await _sut.NextTrackAsync();

        // Assert
        Assert.Equal("T2", _sut.Title);
        _mockAudioEngine.Verify(e => e.LoadAsync(t2), Times.Once);
    }

    [Fact]
    public async Task PreviousTrackAsync_RestartsTrackIfPositionGreaterThanThreshold()
    {
        // Arrange
        var t1 = new Track(Guid.NewGuid(), "p1", "h1", "T1", "A1", "Alb", 1, 10000, false, DateTimeOffset.UtcNow);
        await _sut.PlayTrackAsync(t1);
        _mockAudioEngine.Setup(e => e.CurrentPositionMs).Returns(5000);
        // Fake the internal state update mechanism
        _sut.UpdateProgress(); 

        // Act
        await _sut.PreviousTrackAsync();

        // Assert
        _mockAudioEngine.Verify(e => e.Seek(0), Times.Once);
    }

    [Fact]
    public void Volume_SyncsToEngine()
    {
        // Arrange
        float volume = 0.5f;

        // Act
        _sut.Volume = volume;

        // Assert
        _mockAudioEngine.VerifySet(e => e.Volume = volume, Times.Once);
    }
}
