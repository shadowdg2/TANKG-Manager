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
    private readonly Mock<IUserInteractionService> _interactionServiceMock = new();
    private readonly Mock<IAudioEngine> _audioEngineMockPlayer = new();
    private readonly PlayerViewModel _playerViewModel;
    private readonly SyncMappingViewModel _vm;

    public SyncMappingViewModelTests()
    {
        _playerViewModel = new PlayerViewModel(_audioEngineMockPlayer.Object);
        _vm = new SyncMappingViewModel(_audioEngineMock.Object, _syncEngineMock.Object, _mappingRepositoryMock.Object, _interactionServiceMock.Object, _playerViewModel);
    }

    [Fact]
    public async Task CaptureQuickTimestamp_AddsToRepository()
    {
        var track = new Track(Guid.NewGuid(), "test.mp3", "hash", "Title", "Artist", "Album", 1, 10000, false, DateTimeOffset.Now);
        _vm.CurrentTrack = track;
        _audioEngineMock.Setup(a => a.CurrentPositionMs).Returns(5000);
        _interactionServiceMock.Setup(i => i.PromptForBankAndPosition(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>()))
            .Returns((1, 2)); // Bank 1, Position 2

        _vm.CaptureQuickTimestampCommand.Execute(null);

        _mappingRepositoryMock.Verify(r => r.AddAsync(It.Is<MappingEvent>(m => m.TimestampMs == 5000 && m.TrackId == track.Id && m.Bank == 1 && m.Position == 2)), Times.Once);
    }

    [Fact]
    public async Task AddInitialPreset_AddsToRepository()
    {
        var track = new Track(Guid.NewGuid(), "test.mp3", "hash", "Title", "Artist", "Album", 1, 10000, false, DateTimeOffset.Now);
        _vm.CurrentTrack = track;
        
        _vm.AddInitialPresetCommand.Execute(null);

        _mappingRepositoryMock.Verify(r => r.AddAsync(It.Is<MappingEvent>(m => m.TimestampMs == 0 && m.TrackId == track.Id)), Times.Once);
    }

    [Fact]
    public async Task CaptureQuickTimestamp_DoesNotAdd_WhenUserCancels()
    {
        var track = new Track(Guid.NewGuid(), "test.mp3", "hash", "Title", "Artist", "Album", 1, 10000, false, DateTimeOffset.Now);
        _vm.CurrentTrack = track;
        _audioEngineMock.Setup(a => a.CurrentPositionMs).Returns(5000);
        _interactionServiceMock.Setup(i => i.PromptForBankAndPosition(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>()))
            .Returns(default((int, int)?)); // Usuário cancelou

        _vm.CaptureQuickTimestampCommand.Execute(null);

        _mappingRepositoryMock.Verify(r => r.AddAsync(It.IsAny<MappingEvent>()), Times.Never);
    }

    [Fact]
    public async Task CaptureQuickTimestamp_DoesNotAdd_DuplicateTimestamp()
    {
        var track = new Track(Guid.NewGuid(), "test.mp3", "hash", "Title", "Artist", "Album", 1, 10000, false, DateTimeOffset.Now);
        
        // Configurar evento existente ANTES de definir CurrentTrack (que dispara LoadTrackMappingsAsync)
        var existingEvent = new MappingEvent(Guid.NewGuid(), track.Id, 5020, MidiActionType.ProgramChange, 1, 1);
        _mappingRepositoryMock.Setup(r => r.GetByTrackIdAsync(track.Id))
            .ReturnsAsync(new List<MappingEvent> { existingEvent });
        
        _vm.CurrentTrack = track;
        _audioEngineMock.Setup(a => a.CurrentPositionMs).Returns(5000);
        _interactionServiceMock.Setup(i => i.PromptForBankAndPosition(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>()))
            .Returns((2, 3));

        _vm.CaptureQuickTimestampCommand.Execute(null);

        _mappingRepositoryMock.Verify(r => r.AddAsync(It.IsAny<MappingEvent>()), Times.Never);
    }

    [Fact]
    public async Task CaptureQuickTimestamp_UsesSelectedBankAndPosition()
    {
        var track = new Track(Guid.NewGuid(), "test.mp3", "hash", "Title", "Artist", "Album", 1, 10000, false, DateTimeOffset.Now);
        _vm.CurrentTrack = track;
        _audioEngineMock.Setup(a => a.CurrentPositionMs).Returns(12345);
        _interactionServiceMock.Setup(i => i.PromptForBankAndPosition(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>()))
            .Returns((9, 4)); // Banco 9, Posição 4 (PC 35)

        _vm.CaptureQuickTimestampCommand.Execute(null);

        _mappingRepositoryMock.Verify(r => r.AddAsync(It.Is<MappingEvent>(m => 
            m.TimestampMs == 12345 && 
            m.TrackId == track.Id && 
            m.Bank == 9 && 
            m.Position == 4 && 
            m.ProgramNumber == 35)), Times.Once);
    }

    [Fact]
    public async Task CaptureQuickTimestamp_CallsUpdatePosition_AfterAddingEvent()
    {
        // Arrange
        var track = new Track(Guid.NewGuid(), "test.mp3", "hash", "Title", "Artist", "Album", 1, 10000, false, DateTimeOffset.Now);
        _vm.CurrentTrack = track;
        _audioEngineMock.Setup(a => a.CurrentPositionMs).Returns(5000);
        _interactionServiceMock.Setup(i => i.PromptForBankAndPosition(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>()))
            .Returns((2, 3));
        _mappingRepositoryMock.Setup(r => r.GetByTrackIdAsync(track.Id))
            .ReturnsAsync(new List<MappingEvent>());

        // Act
        _vm.CaptureQuickTimestampCommand.Execute(null);

        // Assert: UpdatePosition deve ser chamado com a posição atual do áudio
        // para que o preset recém-adicionado seja avaliado e enviado se estiver no modo Automático
        _syncEngineMock.Verify(s => s.UpdatePosition(5000), Times.Once);
    }

    [Fact]
    public async Task AddInitialPreset_CallsUpdatePosition_AfterAddingEvent()
    {
        // Arrange
        var track = new Track(Guid.NewGuid(), "test.mp3", "hash", "Title", "Artist", "Album", 1, 10000, false, DateTimeOffset.Now);
        _vm.CurrentTrack = track;
        _audioEngineMock.Setup(a => a.CurrentPositionMs).Returns(0);
        _mappingRepositoryMock.Setup(r => r.GetByTrackIdAsync(track.Id))
            .ReturnsAsync(new List<MappingEvent>());

        // Act
        _vm.AddInitialPresetCommand.Execute(null);

        // Assert
        _syncEngineMock.Verify(s => s.UpdatePosition(0), Times.Once);
    }
}
