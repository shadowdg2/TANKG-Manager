using Moq;
using TANKGManager.Core.Models;
using TANKGManager.Core.Repositories;
using TANKGManager.Core.Services;
using TANKGManager.Core.ViewModels;

namespace TANKGManager.Tests.ViewModels;

/// <summary>
/// Testes do Timeline Editor usando o SyncEngine REAL e um repositório em memória,
/// para validar de ponta a ponta: ação na timeline → persistência → recarga/reordenação no SyncEngine.
/// </summary>
public sealed class TimelineEditorViewModelTests
{
    private const long TrackDurationMs = 100_000;

    private readonly InMemoryMappingRepository _repository = new();
    private readonly Mock<IMidiService> _midiMock = new();
    private readonly Mock<IAudioEngine> _audioMock = new();
    private readonly Mock<IUserInteractionService> _interactionMock = new();
    private readonly Mock<IWaveformService> _waveformMock = new();
    private readonly SyncEngine _syncEngine;
    private readonly SyncMappingViewModel _syncVm;
    private readonly TimelineEditorViewModel _sut;
    private readonly Track _track;

    public TimelineEditorViewModelTests()
    {
        _syncEngine = new SyncEngine(_midiMock.Object, _repository);
        var player = new PlayerViewModel(new Mock<IAudioEngine>().Object);
        _syncVm = new SyncMappingViewModel(_audioMock.Object, _syncEngine, _repository, _interactionMock.Object, player, _waveformMock.Object);
        _sut = _syncVm.Timeline;
        _track = new Track(Guid.NewGuid(), "song.mp3", "hash", "Song", "Artist", "Album", 1, TrackDurationMs, false, DateTimeOffset.UtcNow);
    }

    private async Task LoadTrackAsync(params MappingEvent[] events)
    {
        foreach (var ev in events) _repository.Seed(ev);
        _syncVm.CurrentTrack = _track;
        await _syncVm.ReloadMappingsAsync();
    }

    private MappingEvent Event(long ms, int bank = 1, int position = 1) =>
        new(Guid.NewGuid(), _track.Id, ms, MidiActionType.ProgramChange, bank, position);

    #region Adicionar

    [Fact]
    public async Task AddEventAtTimestamp_PersistsSelectsAndReloadsSyncEngine()
    {
        await LoadTrackAsync();
        _syncVm.CurrentMode = SyncMode.Rehearsal;

        var ok = await _sut.AddEventAtTimestampAsync(30_000);

        Assert.True(ok);
        var stored = Assert.Single(_repository.All);
        Assert.Equal(30_000, stored.TimestampMs);
        Assert.Equal(_track.Id, stored.TrackId);
        Assert.Single(_sut.Markers);
        Assert.Equal(stored.Id, _sut.SelectedEvent?.Id);
        Assert.Equal("00:30.000", _sut.EditTimestampText);
        // SyncEngine foi recarregado: a partir de 0ms o próximo evento é o recém-criado
        Assert.Equal(stored.Id, _syncEngine.GetStateSnapshot().NextEvent?.Id);
    }

    [Fact]
    public async Task AddEventAtTimestamp_CopiesPresetFromPreviousEvent()
    {
        await LoadTrackAsync(Event(0, 3, 2), Event(50_000, 7, 4));

        await _sut.AddEventAtTimestampAsync(20_000);

        var added = _repository.All.Single(e => e.TimestampMs == 20_000);
        Assert.Equal(3, added.Bank);
        Assert.Equal(2, added.Position);
    }

    [Fact]
    public async Task AddEventAtTimestamp_DefaultsTo1A_WhenNoPreviousEvent()
    {
        await LoadTrackAsync(Event(50_000, 7, 4));

        await _sut.AddEventAtTimestampAsync(10_000);

        var added = _repository.All.Single(e => e.TimestampMs == 10_000);
        Assert.Equal(1, added.Bank);
        Assert.Equal(1, added.Position);
    }

    [Fact]
    public async Task AddEventAtTimestamp_RejectsTooCloseToExistingEvent()
    {
        await LoadTrackAsync(Event(10_000));

        var ok = await _sut.AddEventAtTimestampAsync(10_030);

        Assert.False(ok);
        Assert.Single(_repository.All);
    }

    [Fact]
    public async Task AddEventAtTimestamp_ClampsToTrackDuration()
    {
        await LoadTrackAsync();

        await _sut.AddEventAtTimestampAsync(250_000);

        Assert.Equal(TrackDurationMs, Assert.Single(_repository.All).TimestampMs);
    }

    [Fact]
    public async Task AddEventAtTimestamp_Fails_WithoutTrack()
    {
        var ok = await _sut.AddEventAtTimestampAsync(1_000);

        Assert.False(ok);
        Assert.Empty(_repository.All);
    }

    #endregion

    #region Mover

    [Fact]
    public async Task MoveEventTimestamp_PersistsAndReordersEvents()
    {
        var a = Event(10_000, 1, 1);
        var b = Event(20_000, 2, 2);
        await LoadTrackAsync(a, b);
        _syncVm.CurrentMode = SyncMode.Rehearsal;

        var ok = await _sut.MoveEventTimestampAsync(a.Id, 30_000);

        Assert.True(ok);
        Assert.Equal(30_000, _repository.Get(a.Id).TimestampMs);
        // Coleção compartilhada e marcadores reordenados: B (20s) antes de A (30s)
        Assert.Equal([b.Id, a.Id], _syncVm.Events.Select(e => e.Id));
        Assert.Equal([b.Id, a.Id], _sut.Markers.Select(m => m.Id));
        // SyncEngine reordenado: em 25s o ativo é B e o próximo é A
        _syncEngine.UpdatePosition(25_000);
        var snapshot = _syncEngine.GetStateSnapshot();
        Assert.Equal(b.Id, snapshot.ActiveEvent?.Id);
        Assert.Equal(a.Id, snapshot.NextEvent?.Id);
    }

    [Fact]
    public async Task MoveEventTimestamp_KeepsSelectionAfterReload()
    {
        var a = Event(10_000);
        await LoadTrackAsync(a);
        _sut.SelectEvent(a.Id);

        await _sut.MoveEventTimestampAsync(a.Id, 40_000);

        Assert.Equal(a.Id, _sut.SelectedEvent?.Id);
        Assert.Equal(40_000, _sut.SelectedEvent?.TimestampMs);
        Assert.True(_sut.SelectedMarker?.IsSelected);
    }

    [Fact]
    public async Task MoveEventTimestamp_RejectsCollision()
    {
        var a = Event(10_000);
        var b = Event(20_000);
        await LoadTrackAsync(a, b);

        var ok = await _sut.MoveEventTimestampAsync(a.Id, 20_010);

        Assert.False(ok);
        Assert.Equal(10_000, _repository.Get(a.Id).TimestampMs);
    }

    [Fact]
    public async Task MoveInitialPreset_InAutomatic_AsksConfirmation_AndKeepsItWhenDeclined()
    {
        var initial = Event(0);
        await LoadTrackAsync(initial, Event(30_000));
        _syncVm.CurrentMode = SyncMode.Automatic;
        _interactionMock.Setup(i => i.Confirm(It.IsAny<string>(), It.IsAny<string>())).Returns(false);

        var ok = await _sut.MoveEventTimestampAsync(initial.Id, 5_000);

        Assert.False(ok);
        _interactionMock.Verify(i => i.Confirm(It.IsAny<string>(), It.IsAny<string>()), Times.Once);
        Assert.Equal(0, _repository.Get(initial.Id).TimestampMs);
        Assert.Equal(SyncMode.Automatic, _syncVm.CurrentMode);
    }

    [Fact]
    public async Task MoveInitialPreset_InAutomatic_WhenConfirmed_MovesAndFallsBackToRehearsal()
    {
        var initial = Event(0);
        await LoadTrackAsync(initial);
        _syncVm.CurrentMode = SyncMode.Automatic;
        _interactionMock.Setup(i => i.Confirm(It.IsAny<string>(), It.IsAny<string>())).Returns(true);

        var ok = await _sut.MoveEventTimestampAsync(initial.Id, 5_000);

        Assert.True(ok);
        Assert.Equal(5_000, _repository.Get(initial.Id).TimestampMs);
        Assert.Equal(SyncMode.Rehearsal, _syncEngine.CurrentMode);
        Assert.Equal(SyncMode.Rehearsal, _syncVm.CurrentMode); // UI coerente com o motor
    }

    [Fact]
    public async Task MoveInitialPreset_InRehearsal_DoesNotAskConfirmation()
    {
        var initial = Event(0);
        await LoadTrackAsync(initial);
        _syncVm.CurrentMode = SyncMode.Rehearsal;

        var ok = await _sut.MoveEventTimestampAsync(initial.Id, 5_000);

        Assert.True(ok);
        _interactionMock.Verify(i => i.Confirm(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    #endregion

    #region Arrasto (pré-visualização)

    [Fact]
    public async Task PreviewMove_DoesNotPersist_AndCancelRestoresPosition()
    {
        var a = Event(10_000);
        await LoadTrackAsync(a);
        var marker = _sut.Markers.Single();

        _sut.PreviewMove(a.Id, 60_000);
        Assert.Equal(60_000, marker.DisplayTimestampMs);
        Assert.Equal(10_000, _repository.Get(a.Id).TimestampMs);

        _sut.CancelPreview(a.Id);
        Assert.Equal(10_000, marker.DisplayTimestampMs);
    }

    [Fact]
    public async Task CommitMove_WhenRejected_RevertsMarkerToSavedPosition()
    {
        var a = Event(10_000);
        var b = Event(20_000);
        await LoadTrackAsync(a, b);
        var marker = _sut.Markers.First(m => m.Id == a.Id);

        _sut.PreviewMove(a.Id, 20_000);
        var ok = await _sut.CommitMoveAsync(a.Id, 20_000);

        Assert.False(ok);
        Assert.Equal(10_000, marker.DisplayTimestampMs);
    }

    #endregion

    #region Editar Banco/Posição/Tempo

    [Fact]
    public async Task UpdateEventPreset_PersistsNewBankAndPosition()
    {
        var a = Event(10_000, 1, 1);
        await LoadTrackAsync(a);

        var ok = await _sut.UpdateEventPresetAsync(a.Id, 9, 4);

        Assert.True(ok);
        var stored = _repository.Get(a.Id);
        Assert.Equal(9, stored.Bank);
        Assert.Equal(4, stored.Position);
        Assert.Equal(35, stored.ProgramNumber);
        Assert.Equal("9D", _sut.Markers.Single().PresetCode);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(10, 1)]
    [InlineData(1, 0)]
    [InlineData(1, 5)]
    public async Task UpdateEventPreset_RejectsOutOfRangeValues(int bank, int position)
    {
        var a = Event(10_000, 2, 2);
        await LoadTrackAsync(a);

        var ok = await _sut.UpdateEventPresetAsync(a.Id, bank, position);

        Assert.False(ok);
        Assert.Equal(2, _repository.Get(a.Id).Bank);
    }

    [Fact]
    public async Task ApplySelectedEdits_UpdatesBankPositionAndExactTime_InOneSave()
    {
        var a = Event(10_000, 1, 1);
        await LoadTrackAsync(a);
        _sut.SelectEvent(a.Id);

        _sut.EditBank = 4;
        _sut.EditPosition = 2;
        _sut.EditTimestampText = "01:15.250";
        var ok = await _sut.ApplySelectedEditsAsync();

        Assert.True(ok);
        Assert.Equal(1, _repository.UpdateCount);
        var stored = _repository.Get(a.Id);
        Assert.Equal(75_250, stored.TimestampMs);
        Assert.Equal(4, stored.Bank);
        Assert.Equal(2, stored.Position);
    }

    [Fact]
    public async Task ApplySelectedEdits_AcceptsRawMilliseconds()
    {
        var a = Event(10_000);
        await LoadTrackAsync(a);
        _sut.SelectEvent(a.Id);

        _sut.EditTimestampText = "12345";
        await _sut.ApplySelectedEditsAsync();

        Assert.Equal(12_345, _repository.Get(a.Id).TimestampMs);
    }

    [Fact]
    public async Task ApplySelectedEdits_RejectsInvalidTime()
    {
        var a = Event(10_000);
        await LoadTrackAsync(a);
        _sut.SelectEvent(a.Id);

        _sut.EditTimestampText = "1:99";
        var ok = await _sut.ApplySelectedEditsAsync();

        Assert.False(ok);
        Assert.Equal(0, _repository.UpdateCount);
    }

    #endregion

    #region Excluir

    [Fact]
    public async Task DeleteSelectedEvent_RemovesFromRepositoryAndSyncEngine()
    {
        var a = Event(10_000);
        await LoadTrackAsync(a);
        _syncVm.CurrentMode = SyncMode.Rehearsal;
        _sut.SelectEvent(a.Id);

        var ok = await _sut.DeleteSelectedEventAsync();

        Assert.True(ok);
        Assert.Empty(_repository.All);
        Assert.Empty(_sut.Markers);
        Assert.False(_sut.HasSelection);
        Assert.Null(_syncEngine.GetStateSnapshot().NextEvent);
    }

    [Fact]
    public async Task DeleteSelectedEvent_ViaCommand_Works()
    {
        var a = Event(10_000);
        await LoadTrackAsync(a);
        _sut.SelectEvent(a.Id);

        Assert.True(_sut.DeleteSelectedEventCommand.CanExecute(null));
        _sut.DeleteSelectedEventCommand.Execute(null);

        Assert.Empty(_repository.All);
    }

    [Fact]
    public async Task DeleteSelectedEvent_CannotExecute_WithoutSelection()
    {
        await LoadTrackAsync(Event(10_000));

        Assert.False(_sut.DeleteSelectedEventCommand.CanExecute(null));
        Assert.False(await _sut.DeleteSelectedEventAsync());
        Assert.Single(_repository.All);
    }

    [Fact]
    public async Task DeleteInitialPreset_InAutomatic_KeepsItWhenDeclined()
    {
        var initial = Event(0);
        await LoadTrackAsync(initial);
        _syncVm.CurrentMode = SyncMode.Automatic;
        _interactionMock.Setup(i => i.Confirm(It.IsAny<string>(), It.IsAny<string>())).Returns(false);
        _sut.SelectEvent(initial.Id);

        var ok = await _sut.DeleteSelectedEventAsync();

        Assert.False(ok);
        Assert.Single(_repository.All);
    }

    #endregion

    #region Ajuste fino

    [Theory]
    [InlineData(10)]
    [InlineData(100)]
    [InlineData(1000)]
    [InlineData(-10)]
    [InlineData(-1000)]
    public async Task Nudge_MovesSelectedEventByDelta_AndPersists(long delta)
    {
        var a = Event(20_000);
        await LoadTrackAsync(a);
        _sut.SelectEvent(a.Id);

        var ok = await _sut.NudgeSelectedEventAsync(delta);

        Assert.True(ok);
        Assert.Equal(20_000 + delta, _repository.Get(a.Id).TimestampMs);
        Assert.Equal(a.Id, _sut.SelectedEvent?.Id); // continua selecionado para cliques seguidos
    }

    [Fact]
    public async Task NudgeCommand_ParsesStringParameter()
    {
        var a = Event(20_000);
        await LoadTrackAsync(a);
        _sut.SelectEvent(a.Id);

        _sut.NudgeCommand.Execute("-100");

        Assert.Equal(19_900, _repository.Get(a.Id).TimestampMs);
    }

    [Fact]
    public async Task Nudge_ClampsAtStart_AndReportsWhenAlreadyThere()
    {
        var a = Event(50);
        await LoadTrackAsync(a);
        _syncVm.CurrentMode = SyncMode.Rehearsal;
        _sut.SelectEvent(a.Id);

        Assert.True(await _sut.NudgeSelectedEventAsync(-1000));
        Assert.Equal(0, _repository.Get(a.Id).TimestampMs);

        Assert.False(await _sut.NudgeSelectedEventAsync(-10));
        Assert.Contains("início", _sut.StatusMessage);
    }

    [Fact]
    public async Task Nudge_RespectsCollisionRule()
    {
        var a = Event(10_000);
        var b = Event(10_080);
        await LoadTrackAsync(a, b);
        _sut.SelectEvent(a.Id);

        var ok = await _sut.NudgeSelectedEventAsync(100); // cairia a 20 ms de B

        Assert.False(ok);
        Assert.Equal(10_000, _repository.Get(a.Id).TimestampMs);
    }

    [Fact]
    public async Task Nudge_WithoutSelection_DoesNothing()
    {
        await LoadTrackAsync(Event(10_000));

        Assert.False(_sut.NudgeCommand.CanExecute("10"));
        Assert.False(await _sut.NudgeSelectedEventAsync(10));
        Assert.Equal(0, _repository.UpdateCount);
    }

    #endregion

    #region Waveform

    [Fact]
    public async Task ChangingTrack_LoadsWaveformPeaks()
    {
        float[] peaks = [0.2f, 1f, 0.5f];
        _waveformMock.Setup(w => w.GetWaveformAsync(_track, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new WaveformData(peaks, TrackDurationMs));

        await LoadTrackAsync();

        Assert.Same(peaks, _sut.WaveformPeaks);
        Assert.False(_sut.IsWaveformLoading);
    }

    [Fact]
    public async Task Waveform_IsCleared_WhenServiceReturnsNullOrFails()
    {
        _waveformMock.Setup(w => w.GetWaveformAsync(It.IsAny<Track>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new IOException("falha de leitura"));

        await LoadTrackAsync();

        Assert.Null(_sut.WaveformPeaks);
        Assert.False(_sut.IsWaveformLoading);
    }

    [Fact]
    public async Task SlowWaveformOfPreviousTrack_IsDiscarded_WhenTrackChanges()
    {
        var slow = new TaskCompletionSource<WaveformData?>();
        var otherTrack = new Track(Guid.NewGuid(), "other.mp3", "h2", "Other", "A", "Al", 1, 50_000, false, DateTimeOffset.UtcNow);
        float[] otherPeaks = [1f];
        _waveformMock.Setup(w => w.GetWaveformAsync(_track, It.IsAny<CancellationToken>())).Returns(slow.Task);
        _waveformMock.Setup(w => w.GetWaveformAsync(otherTrack, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new WaveformData(otherPeaks, 50_000));

        _syncVm.CurrentTrack = _track;      // começa a carregar (lento)
        _syncVm.CurrentTrack = otherTrack;  // troca antes de terminar
        slow.SetResult(new WaveformData([0.3f, 0.3f], TrackDurationMs)); // resultado antigo chega depois
        await Task.Yield();

        Assert.Same(otherPeaks, _sut.WaveformPeaks);
    }

    #endregion

    #region Recolher / expandir

    [Fact]
    public void Timeline_StartsExpanded_AndToggleCommandCollapsesAndExpands()
    {
        Assert.True(_sut.IsExpanded);

        _sut.ToggleExpandedCommand.Execute(null);
        Assert.False(_sut.IsExpanded);

        _sut.ToggleExpandedCommand.Execute(null);
        Assert.True(_sut.IsExpanded);
    }

    [Fact]
    public async Task CollapsingTimeline_DoesNotAffectEventsOrSync()
    {
        await LoadTrackAsync(Event(0), Event(10_000));

        _sut.IsExpanded = false;

        Assert.Equal(2, _sut.Markers.Count);
        Assert.Equal(2, _repository.All.Count);
        Assert.Equal("2 marcadores", _sut.MarkersSummary);
    }

    #endregion

    #region Evento ativo e erros

    [Fact]
    public async Task ActiveMarker_FollowsSyncEnginePosition()
    {
        var initial = Event(0);
        var second = Event(10_000, 2, 1);
        await LoadTrackAsync(initial, second);
        _syncVm.CurrentMode = SyncMode.Rehearsal;

        _audioMock.Setup(a => a.CurrentPositionMs).Returns(15_000);
        _syncVm.UpdateSyncPosition();

        Assert.True(_sut.Markers.Single(m => m.Id == second.Id).IsActive);
        Assert.False(_sut.Markers.Single(m => m.Id == initial.Id).IsActive);
    }

    [Fact]
    public async Task RepositoryFailure_ReportsStatus_AndReturnsFalse()
    {
        await LoadTrackAsync();
        _repository.FailNextWrite = true;

        var ok = await _sut.AddEventAtTimestampAsync(5_000);

        Assert.False(ok);
        Assert.Contains("Erro", _sut.StatusMessage);
    }

    #endregion

    /// <summary>
    /// Repositório em memória com o mesmo contrato do SqliteMappingRepository
    /// (GetByTrackIdAsync devolve ordenado por TimestampMs).
    /// </summary>
    private sealed class InMemoryMappingRepository : IMappingRepository
    {
        private readonly Dictionary<Guid, MappingEvent> _events = [];

        public IReadOnlyList<MappingEvent> All => _events.Values.ToList();
        public int UpdateCount { get; private set; }
        public bool FailNextWrite { get; set; }

        public void Seed(MappingEvent ev) => _events[ev.Id] = ev;
        public MappingEvent Get(Guid id) => _events[id];

        public Task<IReadOnlyList<MappingEvent>> GetByTrackIdAsync(Guid trackId) =>
            Task.FromResult<IReadOnlyList<MappingEvent>>(
                _events.Values.Where(e => e.TrackId == trackId).OrderBy(e => e.TimestampMs).ToList());

        public Task<IReadOnlyList<MappingEvent>> GetByMapIdAsync(Guid mapId) =>
            Task.FromResult<IReadOnlyList<MappingEvent>>(
                _events.Values.Where(e => e.MapId == mapId).OrderBy(e => e.TimestampMs).ToList());

        public Task<MappingEvent> AddAsync(MappingEvent mappingEvent)
        {
            ThrowIfFailing();
            _events[mappingEvent.Id] = mappingEvent;
            return Task.FromResult(mappingEvent);
        }

        public Task UpdateAsync(MappingEvent mappingEvent)
        {
            ThrowIfFailing();
            UpdateCount++;
            _events[mappingEvent.Id] = mappingEvent;
            return Task.CompletedTask;
        }

        public Task DeleteAsync(Guid id)
        {
            ThrowIfFailing();
            _events.Remove(id);
            return Task.CompletedTask;
        }

        public Task ReplaceTrackMappingsAsync(Guid trackId, IEnumerable<MappingEvent> newMappings)
        {
            ThrowIfFailing();
            foreach (var id in _events.Values.Where(e => e.TrackId == trackId).Select(e => e.Id).ToList())
                _events.Remove(id);
            foreach (var ev in newMappings)
                _events[ev.Id] = ev;
            return Task.CompletedTask;
        }

        private void ThrowIfFailing()
        {
            if (!FailNextWrite) return;
            FailNextWrite = false;
            throw new InvalidOperationException("Falha simulada de banco de dados.");
        }
    }
}
