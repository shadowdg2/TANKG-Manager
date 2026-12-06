using Moq;
using TANKGManager.Core.Models;
using TANKGManager.Core.Repositories;
using TANKGManager.Core.Services;
using TANKGManager.Core.ViewModels;

namespace TANKGManager.Tests.ViewModels;

public sealed class SyncMappingViewModelTests
{
    private readonly Mock<IAudioEngine> _audioEngineMock = new();
    private readonly Mock<ISyncEngine> _syncEngineMock = new();
    private readonly Mock<IMappingRepository> _mappingRepositoryMock = new();
    private readonly Mock<IAudioEngine> _audioEngineMockPlayer = new();
    private readonly PlayerViewModel _playerViewModel;
    private readonly SyncMappingViewModel _vm;

    public SyncMappingViewModelTests()
    {
        _playerViewModel = new PlayerViewModel(_audioEngineMockPlayer.Object);
        _vm = new SyncMappingViewModel(_audioEngineMock.Object, _syncEngineMock.Object, _mappingRepositoryMock.Object, _playerViewModel);
    }

    [Fact]
    public async Task CaptureQuickTimestamp_AddsToRepository()
    {
        var track = new Track(Guid.NewGuid(), "test.mp3", "hash", "Title", "Artist", "Album", 1, 10000, false, DateTimeOffset.Now);
        _vm.CurrentTrack = track;
        _audioEngineMock.Setup(a => a.CurrentPositionMs).Returns(5000);
        
        _vm.CaptureQuickTimestampCommand.Execute(null);

        _mappingRepositoryMock.Verify(r => r.AddAsync(It.Is<MappingEvent>(m => m.TimestampMs == 5000 && m.TrackId == track.Id)), Times.Once);
    }

    [Fact]
    public async Task AddInitialPreset_AddsToRepository()
    {
        var track = new Track(Guid.NewGuid(), "test.mp3", "hash", "Title", "Artist", "Album", 1, 10000, false, DateTimeOffset.Now);
        _vm.CurrentTrack = track;
        
        _vm.AddInitialPresetCommand.Execute(null);

        _mappingRepositoryMock.Verify(r => r.AddAsync(It.Is<MappingEvent>(m => m.TimestampMs == 0 && m.TrackId == track.Id)), Times.Once);
    }
}
