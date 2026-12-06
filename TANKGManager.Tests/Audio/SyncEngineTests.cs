using Moq;
using TANKGManager.Core.Models;
using TANKGManager.Core.Repositories;
using TANKGManager.Core.Services;

namespace TANKGManager.Tests.Audio;

public sealed class SyncEngineTests
{
    private readonly Mock<IMidiService> _midiServiceMock = new();
    private readonly Mock<IMappingRepository> _mappingRepositoryMock = new();
    private readonly SyncEngine _engine;

    public SyncEngineTests()
    {
        _engine = new SyncEngine(_midiServiceMock.Object, _mappingRepositoryMock.Object);
    }

    [Fact]
    public async Task AutomaticMode_Fails_WithoutInitialPreset()
    {
        var trackId = Guid.NewGuid();
        _mappingRepositoryMock.Setup(r => r.GetByTrackIdAsync(trackId))
            .ReturnsAsync(new List<MappingEvent> { new MappingEvent(Guid.NewGuid(), trackId, 1000, MidiActionType.ProgramChange, 1, 1) });

        await _engine.LoadTrackMappingsAsync(trackId);

        Assert.Throws<InvalidOperationException>(() => _engine.SetMode(SyncMode.Automatic, 0, false));
    }

    [Fact]
    public async Task AutomaticMode_DispatchesMidi_OnPlaybackStarted()
    {
        var trackId = Guid.NewGuid();
        var mapping = new MappingEvent(Guid.NewGuid(), trackId, 0, MidiActionType.ProgramChange, 1, 1);
        _mappingRepositoryMock.Setup(r => r.GetByTrackIdAsync(trackId))
            .ReturnsAsync(new List<MappingEvent> { mapping });

        await _engine.LoadTrackMappingsAsync(trackId);
        _engine.SetMode(SyncMode.Automatic, 0, true);

        _engine.OnPlaybackStarted(0);

        _midiServiceMock.Verify(m => m.SendProgramChange(1, 1), Times.Once);
    }

    [Fact]
    public async Task UpdatePosition_SendsOnlyFinalCommand_OnSeek()
    {
        var trackId = Guid.NewGuid();
        var m0 = new MappingEvent(Guid.NewGuid(), trackId, 0, MidiActionType.ProgramChange, 1, 1);
        var m1 = new MappingEvent(Guid.NewGuid(), trackId, 1000, MidiActionType.ProgramChange, 1, 2);
        var m2 = new MappingEvent(Guid.NewGuid(), trackId, 2000, MidiActionType.ProgramChange, 1, 3);
        
        _mappingRepositoryMock.Setup(r => r.GetByTrackIdAsync(trackId))
            .ReturnsAsync(new List<MappingEvent> { m0, m1, m2 });

        await _engine.LoadTrackMappingsAsync(trackId);
        _engine.SetMode(SyncMode.Automatic, 0, true);
        _engine.OnPlaybackStarted(0); // Send m0

        _engine.OnSeekCommitted(2500); // Seek to m2

        _midiServiceMock.Verify(m => m.SendProgramChange(1, 1), Times.Once);
        _midiServiceMock.Verify(m => m.SendProgramChange(1, 3), Times.Once);
        _midiServiceMock.Verify(m => m.SendProgramChange(1, 2), Times.Never);
    }

    [Fact]
    public async Task Deduplication_PreventsRepeatedCommands()
    {
        var trackId = Guid.NewGuid();
        var m0 = new MappingEvent(Guid.NewGuid(), trackId, 0, MidiActionType.ProgramChange, 1, 1);
        var m1 = new MappingEvent(Guid.NewGuid(), trackId, 1000, MidiActionType.ProgramChange, 1, 1); // Same preset
        
        _mappingRepositoryMock.Setup(r => r.GetByTrackIdAsync(trackId))
            .ReturnsAsync(new List<MappingEvent> { m0, m1 });

        await _engine.LoadTrackMappingsAsync(trackId);
        _engine.SetMode(SyncMode.Automatic, 0, true);
        
        _engine.OnPlaybackStarted(0); // Sends m0
        _engine.UpdatePosition(1500); // Resolves m1

        _midiServiceMock.Verify(m => m.SendProgramChange(1, 1), Times.Once);
    }

    [Fact]
    public async Task RehearsalMode_DoesNotSendMidi()
    {
        var trackId = Guid.NewGuid();
        var m0 = new MappingEvent(Guid.NewGuid(), trackId, 0, MidiActionType.ProgramChange, 1, 1);
        
        _mappingRepositoryMock.Setup(r => r.GetByTrackIdAsync(trackId))
            .ReturnsAsync(new List<MappingEvent> { m0 });

        await _engine.LoadTrackMappingsAsync(trackId);
        _engine.SetMode(SyncMode.Rehearsal, 0, true);
        
        _engine.OnPlaybackStarted(0);

        _midiServiceMock.Verify(m => m.SendProgramChange(It.IsAny<int>(), It.IsAny<int>()), Times.Never);
        Assert.Equal(m0, _engine.GetStateSnapshot().ActiveEvent);
    }
}
