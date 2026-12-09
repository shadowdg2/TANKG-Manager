using Moq;
using TANKGManager.Core.Models;
using TANKGManager.Core.Services;
using TANKGManager.Core.ViewModels;
using TANKGManager.Tests.Core;

namespace TANKGManager.Tests.Audio;

/// <summary>Botão "Alinhar automaticamente" (7E): aplicar, confiança baixa, deriva, desfazer, cancelar.</summary>
[Collection(LocalizationCollection.Name)]
public sealed class BackingAlignmentViewModelTests
{
    private readonly Mock<IAudioEngine> _engine = new();
    private readonly Mock<IBackingTrackService> _backings = new();
    private readonly Mock<IBackingAlignmentService> _aligner = new();
    private readonly Mock<IUserInteractionService> _ui = new();
    private readonly Track _song = new(Guid.NewGuid(), @"C:\Music\Song.mp3", "h", "Song", "Artist", "Album", 1, 200_000, false, DateTimeOffset.UtcNow);

    public BackingAlignmentViewModelTests()
    {
        var hasBacking = false;
        _engine.SetupGet(e => e.HasBacking).Returns(() => hasBacking);
        _engine.Setup(e => e.LoadAsync(It.IsAny<Track>())).Returns(Task.CompletedTask);
        _engine.Setup(e => e.AttachBackingAsync(It.IsAny<BackingTrack>())).Callback(() => hasBacking = true).Returns(Task.CompletedTask);
        _backings.Setup(s => s.SaveAsync(It.IsAny<BackingTrack>())).Returns(Task.CompletedTask);
        _backings.Setup(s => s.GetForTrackAsync(_song.Id)).ReturnsAsync(
            new BackingTrack(Guid.NewGuid(), _song.Id, @"C:\BT\Song.mp3", 100, 1f, AudioSourceMode.Backing, false, DateTimeOffset.UtcNow));
    }

    private async Task<(PlayerViewModel Player, BackingAlignmentViewModel Vm)> CreateAsync()
    {
        var player = new PlayerViewModel(_engine.Object, albumArtService: null, backingService: _backings.Object);
        await player.PlayTrackAsync(_song);
        return (player, new BackingAlignmentViewModel(player, _aligner.Object, _ui.Object));
    }

    private void GivenResult(BackingAlignmentResult result) =>
        _aligner.Setup(a => a.AnalyzeAsync(_song.FilePath, @"C:\BT\Song.mp3", It.IsAny<IProgress<double>?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(result);

    [Fact]
    public async Task ReliableResult_IsApplied_AndCanBeUndone()
    {
        GivenResult(new BackingAlignmentResult(640, 0.9, []));
        var (player, vm) = await CreateAsync();
        using var _ = player;

        await vm.AlignAsync();

        Assert.Equal(640, player.BackingOffsetMs);
        Assert.True(vm.CanUndo);
        _ui.Verify(u => u.Confirm(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        _backings.Verify(s => s.SaveAsync(It.Is<BackingTrack>(b => b.OffsetMs == 640)), Times.AtLeastOnce);

        vm.UndoCommand.Execute(null);
        Assert.Equal(100, player.BackingOffsetMs);
        Assert.False(vm.CanUndo);
    }

    [Fact]
    public async Task LowConfidence_AsksFirst_AndKeepsTheOffsetIfDeclined()
    {
        GivenResult(new BackingAlignmentResult(5_000, 0.2, []));
        _ui.Setup(u => u.Confirm(It.IsAny<string>(), It.IsAny<string>())).Returns(false);
        var (player, vm) = await CreateAsync();
        using var _ = player;

        await vm.AlignAsync();

        Assert.Equal(100, player.BackingOffsetMs);
        Assert.False(vm.CanUndo);
        _ui.Verify(u => u.Confirm(It.IsAny<string>(), It.IsAny<string>()), Times.Once);

        _ui.Setup(u => u.Confirm(It.IsAny<string>(), It.IsAny<string>())).Returns(true);
        await vm.AlignAsync();
        Assert.Equal(5_000, player.BackingOffsetMs);
    }

    [Fact]
    public async Task Drift_IsReported_WithTheSegments()
    {
        GivenResult(new BackingAlignmentResult(300, 0.9,
        [
            new AlignmentSegment(20_000, 300, 0.9),
            new AlignmentSegment(100_000, 500, 0.9),
            new AlignmentSegment(180_000, 700, 0.9)
        ]));
        var (player, vm) = await CreateAsync();
        using var _ = player;

        await vm.AlignAsync();

        Assert.Equal(300, player.BackingOffsetMs);
        _ui.Verify(u => u.ShowInfo(It.IsAny<string>(), It.Is<string>(t => t.Contains("3:00"))), Times.Once);
    }

    [Fact]
    public async Task Cancel_StopsTheAnalysis_WithoutChangingTheOffset()
    {
        _aligner.Setup(a => a.AnalyzeAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IProgress<double>?>(), It.IsAny<CancellationToken>()))
            .Returns<string, string, IProgress<double>?, CancellationToken>(async (_, _, _, token) =>
            {
                await Task.Delay(Timeout.Infinite, token);
                return new BackingAlignmentResult(0, 1, []);
            });
        var (player, vm) = await CreateAsync();
        using var _ = player;

        var running = vm.AlignAsync();
        Assert.True(vm.IsBusy);
        Assert.True(vm.CancelCommand.CanExecute(null));
        vm.CancelCommand.Execute(null);
        await running;

        Assert.False(vm.IsBusy);
        Assert.Equal(100, player.BackingOffsetMs);
        Assert.False(vm.CanUndo);
    }

    [Fact]
    public async Task UnreadableFile_ShowsAnError()
    {
        _aligner.Setup(a => a.AnalyzeAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IProgress<double>?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("boom"));
        var (player, vm) = await CreateAsync();
        using var _ = player;

        await vm.AlignAsync();

        _ui.Verify(u => u.ShowError(It.IsAny<string>(), "boom"), Times.Once);
        Assert.Equal(100, player.BackingOffsetMs);
    }
}
