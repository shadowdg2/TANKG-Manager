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
        _mockAudioEngine.Setup(e => e.State).Returns(PlaybackState.Playing);
        // Fake the internal state update mechanism
        _sut.UpdateProgress(); 

        // Act
        await _sut.PreviousTrackAsync();

        // Assert
        _mockAudioEngine.Verify(e => e.Seek(0), Times.Once);
    }

    [Fact]
    public void Volume_SendsLogarithmicGainToEngine()
    {
        // A barra em 50% NÃO é metade da amplitude: é −25 dB (≈ 0,056 de ganho).
        _sut.Volume = 0.5f;

        _mockAudioEngine.VerifySet(e => e.Volume = It.Is<float>(g => Math.Abs(g - 0.0562f) < 0.001f), Times.Once);
        Assert.Equal(0.5f, _sut.Volume);
        Assert.Equal(50, _sut.VolumePercent);
    }

    [Theory]
    [InlineData(0f, 0f)]
    [InlineData(1f, 1f)]
    public void Volume_ExtremesAreMuteAndFullVolume(float position, float expectedGain)
    {
        _sut.Volume = 0.3f; // garante que o valor seguinte seja uma mudança
        _sut.Volume = position;
        _mockAudioEngine.VerifySet(e => e.Volume = expectedGain, Times.AtLeastOnce);
    }

    [Fact]
    public void Volume_InitialPositionReflectsEngineGain()
    {
        var engine = new Mock<IAudioEngine>();
        engine.SetupGet(e => e.Volume).Returns(1.0f);
        Assert.Equal(1.0f, new PlayerViewModel(engine.Object).Volume);
        Assert.Equal(100, new PlayerViewModel(engine.Object).VolumePercent);
    }

    [Fact]
    public async Task BeginSeek_PausesAudio_WhenPlaying()
    {
        // Arrange
        var track = new Track(Guid.NewGuid(), "p1", "h1", "T1", "A1", "Alb", 1, 100000, false, DateTimeOffset.UtcNow);
        _mockAudioEngine.Setup(e => e.State).Returns(PlaybackState.Playing);
        _mockAudioEngine.Setup(e => e.TotalDurationMs).Returns(100000);
        await _sut.PlayTrackAsync(track);

        // Act
        _sut.BeginSeek();

        // Assert
        _mockAudioEngine.Verify(e => e.Pause(), Times.Once);
        Assert.True(_sut.IsSeeking);
    }

    [Fact]
    public async Task BeginSeek_DoesNotPause_WhenNotPlaying()
    {
        // Arrange
        var track = new Track(Guid.NewGuid(), "p1", "h1", "T1", "A1", "Alb", 1, 100000, false, DateTimeOffset.UtcNow);
        _mockAudioEngine.Setup(e => e.State).Returns(PlaybackState.Paused);
        _mockAudioEngine.Setup(e => e.TotalDurationMs).Returns(100000);
        await _sut.PlayTrackAsync(track);

        // Act
        _sut.BeginSeek();

        // Assert
        _mockAudioEngine.Verify(e => e.Pause(), Times.Never);
        Assert.True(_sut.IsSeeking);
    }

    [Fact]
    public async Task Scrub_UpdatesPosition_WithoutSeeking()
    {
        // Arrange
        var track = new Track(Guid.NewGuid(), "p1", "h1", "T1", "A1", "Alb", 1, 100000, false, DateTimeOffset.UtcNow);
        _mockAudioEngine.Setup(e => e.State).Returns(PlaybackState.Playing);
        _mockAudioEngine.Setup(e => e.TotalDurationMs).Returns(100000);
        await _sut.PlayTrackAsync(track);
        _sut.BeginSeek();

        // Act
        _sut.Scrub(25000);

        // Assert
        Assert.Equal(25000, _sut.CurrentPositionMs);
        _mockAudioEngine.Verify(e => e.Seek(It.IsAny<long>()), Times.Never);
    }

    [Fact]
    public async Task CommitSeek_SeeksAndResumes_WhenWasPlaying()
    {
        // Arrange
        var track = new Track(Guid.NewGuid(), "p1", "h1", "T1", "A1", "Alb", 1, 100000, false, DateTimeOffset.UtcNow);
        _mockAudioEngine.Setup(e => e.State).Returns(PlaybackState.Playing);
        _mockAudioEngine.Setup(e => e.TotalDurationMs).Returns(100000);
        await _sut.PlayTrackAsync(track);
        // Reset call counts after PlayTrackAsync
        _mockAudioEngine.Invocations.Clear();
        _sut.BeginSeek();
        _sut.Scrub(50000);

        // Act
        _sut.CommitSeek(50000);

        // Assert
        _mockAudioEngine.Verify(e => e.Seek(50000), Times.Once);
        _mockAudioEngine.Verify(e => e.Play(), Times.Once); // Resume
        Assert.False(_sut.IsSeeking);
        Assert.Equal(50000, _sut.CurrentPositionMs);
    }

    [Fact]
    public async Task CommitSeek_SeeksWithoutResume_WhenWasPaused()
    {
        // Arrange
        var track = new Track(Guid.NewGuid(), "p1", "h1", "T1", "A1", "Alb", 1, 100000, false, DateTimeOffset.UtcNow);
        _mockAudioEngine.Setup(e => e.State).Returns(PlaybackState.Paused);
        _mockAudioEngine.Setup(e => e.TotalDurationMs).Returns(100000);
        await _sut.PlayTrackAsync(track);
        // Reset call counts after PlayTrackAsync
        _mockAudioEngine.Invocations.Clear();
        _sut.BeginSeek();
        _sut.Scrub(50000);

        // Act
        _sut.CommitSeek(50000);

        // Assert
        _mockAudioEngine.Verify(e => e.Seek(50000), Times.Once);
        _mockAudioEngine.Verify(e => e.Play(), Times.Never); // Não retoma se estava pausado
        Assert.False(_sut.IsSeeking);
    }

    [Fact]
    public async Task UpdateProgress_DoesNotOverwrite_WhenSeeking()
    {
        // Arrange
        var track = new Track(Guid.NewGuid(), "p1", "h1", "T1", "A1", "Alb", 1, 100000, false, DateTimeOffset.UtcNow);
        _mockAudioEngine.Setup(e => e.State).Returns(PlaybackState.Playing);
        _mockAudioEngine.Setup(e => e.TotalDurationMs).Returns(100000);
        _mockAudioEngine.Setup(e => e.CurrentPositionMs).Returns(10000); // Engine está em 10s
        await _sut.PlayTrackAsync(track);
        _sut.BeginSeek();
        _sut.Scrub(50000); // Usuário arrastou para 50s

        // Act
        _sut.UpdateProgress();

        // Assert: Posição não deve ser sobrescrita pela posição real do engine
        Assert.Equal(50000, _sut.CurrentPositionMs);
    }

    [Fact]
    public async Task CommitSeek_ClampsPosition_ToValidRange()
    {
        // Arrange
        var track = new Track(Guid.NewGuid(), "p1", "h1", "T1", "A1", "Alb", 1, 100000, false, DateTimeOffset.UtcNow);
        _mockAudioEngine.Setup(e => e.State).Returns(PlaybackState.Playing);
        _mockAudioEngine.Setup(e => e.TotalDurationMs).Returns(100000);
        await _sut.PlayTrackAsync(track);
        _sut.BeginSeek();

        // Act: Tentar seek além da duração
        _sut.CommitSeek(150000);

        // Assert: Deve ser clampado para TotalDurationMs
        _mockAudioEngine.Verify(e => e.Seek(100000), Times.Once);
        Assert.Equal(100000, _sut.CurrentPositionMs);
    }
}
