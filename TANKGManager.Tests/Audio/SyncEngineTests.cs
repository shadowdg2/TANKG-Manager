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

    [Fact]
    public async Task ReloadingSameTrack_DoesNotResendActivePreset()
    {
        // Cenário do Timeline Editor: editar um marcador recarrega a faixa durante a reprodução.
        var trackId = Guid.NewGuid();
        var m0 = new MappingEvent(Guid.NewGuid(), trackId, 0, MidiActionType.ProgramChange, 2, 3);
        _mappingRepositoryMock.Setup(r => r.GetByTrackIdAsync(trackId))
            .ReturnsAsync(new List<MappingEvent> { m0 });

        await _engine.LoadTrackMappingsAsync(trackId);
        _engine.SetMode(SyncMode.Automatic, 0, true);
        _engine.OnPlaybackStarted(500);

        await _engine.LoadTrackMappingsAsync(trackId); // recarga após edição
        _engine.UpdatePosition(600);

        _midiServiceMock.Verify(m => m.SendProgramChange(2, 3), Times.Once);
    }

    [Fact]
    public async Task ReloadingSameTrack_SendsWhenActivePresetChanged()
    {
        var trackId = Guid.NewGuid();
        var m0 = new MappingEvent(InitialEventId, trackId, 0, MidiActionType.ProgramChange, 1, 1);
        _mappingRepositoryMock.Setup(r => r.GetByTrackIdAsync(trackId))
            .ReturnsAsync(new List<MappingEvent> { m0 });
        await _engine.LoadTrackMappingsAsync(trackId);
        _engine.SetMode(SyncMode.Automatic, 0, true);
        _engine.OnPlaybackStarted(500);

        // Usuário trocou o preset do evento ativo para 4B na timeline
        var edited = new MappingEvent(InitialEventId, trackId, 0, MidiActionType.ProgramChange, 4, 2);
        _mappingRepositoryMock.Setup(r => r.GetByTrackIdAsync(trackId))
            .ReturnsAsync(new List<MappingEvent> { edited });
        await _engine.LoadTrackMappingsAsync(trackId);
        _engine.UpdatePosition(600);

        _midiServiceMock.Verify(m => m.SendProgramChange(1, 1), Times.Once);
        _midiServiceMock.Verify(m => m.SendProgramChange(4, 2), Times.Once);
    }

    private static readonly Guid InitialEventId = Guid.Parse("5b8f6f0e-2a8b-4d0e-9a3c-0c1f9b6a7d21");

    [Fact]
    public async Task LoadingDifferentTrack_ResetsDeduplication()
    {
        var trackA = Guid.NewGuid();
        var trackB = Guid.NewGuid();
        _mappingRepositoryMock.Setup(r => r.GetByTrackIdAsync(trackA))
            .ReturnsAsync(new List<MappingEvent> { new(Guid.NewGuid(), trackA, 0, MidiActionType.ProgramChange, 1, 1) });
        _mappingRepositoryMock.Setup(r => r.GetByTrackIdAsync(trackB))
            .ReturnsAsync(new List<MappingEvent> { new(Guid.NewGuid(), trackB, 0, MidiActionType.ProgramChange, 1, 1) });

        await _engine.LoadTrackMappingsAsync(trackA);
        _engine.SetMode(SyncMode.Automatic, 0, true);
        _engine.OnPlaybackStarted(0);

        await _engine.LoadTrackMappingsAsync(trackB);
        _engine.OnPlaybackStarted(0);

        // Mesmo preset, mas nova faixa: reenvia para garantir o estado da pedaleira
        _midiServiceMock.Verify(m => m.SendProgramChange(1, 1), Times.Exactly(2));
    }

    [Fact]
    public async Task LoadTrackMappings_OrdersEventsByTimestamp()
    {
        var trackId = Guid.NewGuid();
        var late = new MappingEvent(Guid.NewGuid(), trackId, 5000, MidiActionType.ProgramChange, 3, 1);
        var early = new MappingEvent(Guid.NewGuid(), trackId, 0, MidiActionType.ProgramChange, 1, 1);
        _mappingRepositoryMock.Setup(r => r.GetByTrackIdAsync(trackId))
            .ReturnsAsync(new List<MappingEvent> { late, early }); // fora de ordem

        await _engine.LoadTrackMappingsAsync(trackId);
        _engine.SetMode(SyncMode.Rehearsal, 0, false);
        _engine.UpdatePosition(1000);

        Assert.Equal(early, _engine.GetStateSnapshot().ActiveEvent);
        Assert.Equal(late, _engine.GetStateSnapshot().NextEvent);
    }

    [Fact]
    public async Task InitialPreset_IsSent_WhenAutomaticEnabledBeforePressingPlay()
    {
        // Defeito relatado: Automatic ativado com a música parada em 0ms → ao dar Play o preset de 0ms não saía.
        var trackId = Guid.NewGuid();
        var m0 = new MappingEvent(Guid.NewGuid(), trackId, 0, MidiActionType.ProgramChange, 1, 1);
        var m1 = new MappingEvent(Guid.NewGuid(), trackId, 10_000, MidiActionType.ProgramChange, 2, 1);
        _mappingRepositoryMock.Setup(r => r.GetByTrackIdAsync(trackId))
            .ReturnsAsync(new List<MappingEvent> { m0, m1 });

        await _engine.LoadTrackMappingsAsync(trackId);
        _engine.SetMode(SyncMode.Automatic, 0, isPlaying: false);

        // Relógio de 50ms durante a reprodução a partir do início
        _engine.UpdatePosition(0);
        _engine.UpdatePosition(50);
        _engine.UpdatePosition(100);

        _midiServiceMock.Verify(m => m.SendProgramChange(1, 1), Times.Once);
    }

    [Fact]
    public async Task InitialPreset_IsSent_AfterStopAndPlayFromStart()
    {
        var trackId = Guid.NewGuid();
        var m0 = new MappingEvent(Guid.NewGuid(), trackId, 0, MidiActionType.ProgramChange, 1, 1);
        var m1 = new MappingEvent(Guid.NewGuid(), trackId, 10_000, MidiActionType.ProgramChange, 2, 1);
        _mappingRepositoryMock.Setup(r => r.GetByTrackIdAsync(trackId))
            .ReturnsAsync(new List<MappingEvent> { m0, m1 });

        await _engine.LoadTrackMappingsAsync(trackId);
        _engine.SetMode(SyncMode.Automatic, 0, isPlaying: true); // envia 1A
        _engine.UpdatePosition(12_000);                          // envia 2A
        _engine.UpdatePosition(0);                               // Stop → volta ao início
        _engine.UpdatePosition(50);                              // Play

        _midiServiceMock.Verify(m => m.SendProgramChange(1, 1), Times.Exactly(2));
        _midiServiceMock.Verify(m => m.SendProgramChange(2, 1), Times.Once);
    }
}
