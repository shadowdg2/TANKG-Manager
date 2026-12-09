using System.Collections.ObjectModel;
using System.ComponentModel;
using TANKGManager.Core.Models;
using TANKGManager.Core.Repositories;
using TANKGManager.Core.Services;
using TANKGManager.Core.Utils;
using TANKGManager.Core.Localization;

namespace TANKGManager.Core.ViewModels;

/// <summary>
/// Opção de posição (1..4) exibida como letra (A..D) no editor.
/// </summary>
public sealed record PresetPositionOption(int Value, string Label);

/// <summary>
/// ViewModel do Timeline Editor visual.
///
/// Trabalha sobre o MESMO modelo e infraestrutura do Quick Mapping:
/// - lê os eventos de <see cref="SyncMappingViewModel.Events"/>;
/// - persiste no <see cref="IMappingRepository"/>;
/// - após cada alteração chama <see cref="SyncMappingViewModel.ReloadMappingsAsync"/>,
///   que recarrega o <see cref="ISyncEngine"/> (já reordenado por timestamp).
///
/// Toda regra de negócio (validação, colisão, proteção do preset de 00:00) fica aqui;
/// o controle WPF apenas traduz mouse/teclado em chamadas a estes métodos.
/// </summary>
public sealed class TimelineEditorViewModel : ViewModelBase
{
    /// <summary>
    /// Distância mínima entre dois eventos. Mesmo critério de duplicata usado pelo Quick Mapping.
    /// </summary>
    public const long MinEventSpacingMs = 50;

    private readonly SyncMappingViewModel _owner;
    private readonly IMappingRepository _mappingRepository;
    private readonly IUserInteractionService _interactionService;
    private readonly PlayerViewModel _playerViewModel;
    private readonly IWaveformService? _waveformService;
    private CancellationTokenSource? _waveformCts;
    private float[]? _waveformPeaks;
    private bool _isWaveformLoading;
    private string? _waveformKey;
    private long _waveformDurationMs;

    private Guid? _selectedEventId;
    private Guid? _activeEventId;
    private int _editBank = 1;
    private int _editPosition = 1;
    private string _editTimestampText = string.Empty;
    private string _statusMessage = Loc.T("Timeline_Hint");
    private bool _isExpanded = true;

    public ObservableCollection<TimelineMarkerViewModel> Markers { get; } = [];

    /// <summary>Sincronização dona deste editor (mapas de presets, modo, eventos).</summary>
    public SyncMappingViewModel Sync => _owner;

    private BackingAlignmentViewModel? _alignment;

    /// <summary>Alinhamento automático da faixa Backing (definido pelo app; nulo = botão escondido).</summary>
    public BackingAlignmentViewModel? Alignment
    {
        get => _alignment;
        set => SetProperty(ref _alignment, value);
    }

    /// <summary>Depois de uma troca de idioma: relê os textos do editor e dos marcadores.</summary>
    public void RefreshLocalizedText()
    {
        StatusMessage = Loc.T("Timeline_Hint");
        RefreshAllBindings();
        foreach (var marker in Markers) marker.RefreshAllBindings();
    }

    public IReadOnlyList<int> Banks { get; } = Enumerable.Range(1, 9).ToList();

    public IReadOnlyList<PresetPositionOption> PositionOptions { get; } =
    [
        new(1, "A"),
        new(2, "B"),
        new(3, "C"),
        new(4, "D")
    ];

    public AsyncRelayCommand DeleteSelectedEventCommand { get; }
    public AsyncRelayCommand ApplyEditsCommand { get; }
    public RelayCommand ToggleExpandedCommand { get; }

    /// <summary>
    /// Ajuste fino: move o marcador selecionado pelo deslocamento em ms passado como parâmetro
    /// (ex.: "-100", "10"). Usado pelos botões −1s/−100/−10/+10/+100/+1s.
    /// </summary>
    public AsyncRelayCommand NudgeCommand { get; }

    public TimelineEditorViewModel(
        SyncMappingViewModel owner,
        IMappingRepository mappingRepository,
        IUserInteractionService interactionService,
        PlayerViewModel playerViewModel,
        IWaveformService? waveformService = null)
    {
        _owner = owner ?? throw new ArgumentNullException(nameof(owner));
        _mappingRepository = mappingRepository ?? throw new ArgumentNullException(nameof(mappingRepository));
        _interactionService = interactionService ?? throw new ArgumentNullException(nameof(interactionService));
        _playerViewModel = playerViewModel ?? throw new ArgumentNullException(nameof(playerViewModel));
        _waveformService = waveformService;

        DeleteSelectedEventCommand = new AsyncRelayCommand(DeleteSelectedEventAsync, () => HasSelection);
        ApplyEditsCommand = new AsyncRelayCommand(ApplySelectedEditsAsync, () => HasSelection);
        ToggleExpandedCommand = new RelayCommand(() => IsExpanded = !IsExpanded);
        NudgeCommand = new AsyncRelayCommand(
            p => NudgeSelectedEventAsync(ParseDelta(p)),
            _ => HasSelection);

        _owner.MappingsReloaded += (_, _) => RebuildMarkers();
        _owner.PropertyChanged += OnOwnerPropertyChanged;
        _playerViewModel.PropertyChanged += OnPlayerPropertyChanged;
    }

    #region Estado exibido

    /// <summary>
    /// Timeline expandida (visível) ou recolhida, liberando espaço na tela.
    /// Apenas visual: recolher não altera eventos nem a sincronização MIDI.
    /// </summary>
    public bool IsExpanded
    {
        get => _isExpanded;
        set => SetProperty(ref _isExpanded, value);
    }

    /// <summary>
    /// Picos normalizados (0..1) da forma de onda da faixa atual, ou null enquanto não houver.
    /// </summary>
    public float[]? WaveformPeaks
    {
        get => _waveformPeaks;
        private set => SetProperty(ref _waveformPeaks, value);
    }

    public bool IsWaveformLoading
    {
        get => _isWaveformLoading;
        private set => SetProperty(ref _isWaveformLoading, value);
    }

    /// <summary>
    /// Carrega a forma de onda da faixa em segundo plano. Uma troca de faixa cancela a carga anterior,
    /// para que o waveform de uma música nunca apareça sobre a timeline de outra.
    /// </summary>
    public Task LoadWaveformAsync(Track? track) =>
        LoadWaveformCoreAsync(
            track is null ? null : $"track:{track.Id}",
            track is null || _waveformService is null ? null : ct => _waveformService.GetWaveformAsync(track, ct));

    /// <summary>Forma de onda do arquivo da backing (mapa que segue o tempo da backing).</summary>
    public Task LoadBackingWaveformAsync(string filePath) =>
        LoadWaveformCoreAsync(
            $"backing:{filePath}",
            _waveformService is null ? null : ct => _waveformService.GetFileWaveformAsync(filePath, ct));

    private async Task LoadWaveformCoreAsync(string? key, Func<CancellationToken, Task<WaveformData?>>? load)
    {
        _waveformCts?.Cancel();
        _waveformCts?.Dispose();
        _waveformCts = null;
        WaveformPeaks = null;
        _waveformKey = key;
        _waveformDurationMs = 0;
        OnPropertyChanged(nameof(TotalDurationMs));

        if (load is null)
        {
            IsWaveformLoading = false;
            return;
        }

        var cts = new CancellationTokenSource();
        _waveformCts = cts;
        IsWaveformLoading = true;
        try
        {
            var data = await load(cts.Token);
            if (!cts.IsCancellationRequested)
            {
                WaveformPeaks = data?.Peaks;
                _waveformDurationMs = data?.DurationMs ?? 0;
                OnPropertyChanged(nameof(TotalDurationMs));
            }
        }
        catch (OperationCanceledException)
        {
            // Outra faixa foi selecionada: resultado descartado.
        }
        catch (Exception)
        {
            WaveformPeaks = null; // sem waveform, mas a timeline continua utilizável
        }
        finally
        {
            if (ReferenceEquals(_waveformCts, cts))
                IsWaveformLoading = false;
        }
    }

    /// <summary>Resumo exibido no cabeçalho (útil principalmente com a timeline recolhida).</summary>
    public string MarkersSummary => Markers.Count switch
    {
        0 => Loc.T("Timeline_MarkersNone"),
        1 => Loc.T("Timeline_MarkersOne"),
        var n => Loc.T("Timeline_MarkersMany", n)
    };

    /// <summary>
    /// Posição do playhead no tempo do mapa em uso: o Master Clock (original), ou, num mapa que
    /// segue a backing, o tempo da backing (original + offset).
    /// </summary>
    public long PositionMs => _owner.ToMapTime(_playerViewModel.CurrentPositionMs);

    /// <summary>O mapa em uso segue o tempo da backing: régua, forma de onda e marcadores são os da backing.</summary>
    public bool FollowsBacking => _owner.SelectedMapFollowsBacking;

    /// <summary>Player atual: a faixa "Backing" da timeline usa o offset e a chave dele.</summary>
    public PlayerViewModel Player => _playerViewModel;

    /// <summary>
    /// Duração total usada pela régua. Usa a duração do motor de áudio;
    /// se ainda não houver áudio carregado, cai para a duração gravada na biblioteca.
    /// </summary>
    public long TotalDurationMs => FollowsBacking
        ? (_waveformDurationMs > 0 && _waveformKey?.StartsWith("backing:", StringComparison.Ordinal) == true
            ? _waveformDurationMs
            : Math.Max(0, OriginalDurationMs + _playerViewModel.BackingOffsetMs))
        : OriginalDurationMs;

    private long OriginalDurationMs =>
        _playerViewModel.TotalDurationMs > 0
            ? _playerViewModel.TotalDurationMs
            : _owner.CurrentTrack?.DurationMs ?? 0;

    public bool HasTrack => _owner.CurrentTrack is not null;

    public TimelineMarkerViewModel? SelectedMarker =>
        _selectedEventId is { } id ? Markers.FirstOrDefault(m => m.Id == id) : null;

    public MappingEvent? SelectedEvent => SelectedMarker?.Event;

    public bool HasSelection => SelectedMarker is not null;

    public string SelectedSummary => SelectedMarker is { } m
        ? $"{m.PresetCode} · PC {m.Event.ProgramNumber} · {TimelineMath.FormatTimestamp(m.Event.TimestampMs)}"
        : Loc.T("Timeline_NoSelection");

    public int EditBank
    {
        get => _editBank;
        set => SetProperty(ref _editBank, value);
    }

    public int EditPosition
    {
        get => _editPosition;
        set => SetProperty(ref _editPosition, value);
    }

    /// <summary>Timestamp em edição, aceitando "mm:ss.fff" ou milissegundos.</summary>
    public string EditTimestampText
    {
        get => _editTimestampText;
        set => SetProperty(ref _editTimestampText, value);
    }

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    #endregion

    #region Seleção

    /// <summary>
    /// Seleciona um marcador (ou limpa a seleção com null) e carrega seus valores no painel de edição.
    /// </summary>
    public void SelectEvent(Guid? eventId)
    {
        _selectedEventId = eventId is { } id && Markers.Any(m => m.Id == id) ? id : null;

        foreach (var marker in Markers)
            marker.IsSelected = marker.Id == _selectedEventId;

        LoadEditFieldsFromSelection();
        RaiseSelectionChanged();
    }

    private void LoadEditFieldsFromSelection()
    {
        if (SelectedEvent is { } ev)
        {
            EditBank = ev.Bank ?? 1;
            EditPosition = ev.Position ?? 1;
            EditTimestampText = TimelineMath.FormatTimestamp(ev.TimestampMs);
        }
        else
        {
            EditTimestampText = string.Empty;
        }
    }

    private void RaiseSelectionChanged()
    {
        OnPropertyChanged(nameof(SelectedMarker));
        OnPropertyChanged(nameof(SelectedEvent));
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(SelectedSummary));
        DeleteSelectedEventCommand.RaiseCanExecuteChanged();
        ApplyEditsCommand.RaiseCanExecuteChanged();
        NudgeCommand.RaiseCanExecuteChanged();
    }

    #endregion

    #region Arrasto (pré-visualização sem persistência)

    /// <summary>
    /// Move o marcador apenas visualmente durante o arrasto. Nada é salvo e o SyncEngine não é afetado.
    /// </summary>
    public void PreviewMove(Guid eventId, long timestampMs)
    {
        var marker = Markers.FirstOrDefault(m => m.Id == eventId);
        if (marker is null) return;

        marker.DisplayTimestampMs = TimelineMath.ClampTimestamp(timestampMs, TotalDurationMs);
        if (marker.IsSelected)
            EditTimestampText = TimelineMath.FormatTimestamp(marker.DisplayTimestampMs);
    }

    /// <summary>Desfaz a pré-visualização, devolvendo o marcador ao timestamp salvo.</summary>
    public void CancelPreview(Guid eventId)
    {
        var marker = Markers.FirstOrDefault(m => m.Id == eventId);
        if (marker is null) return;

        marker.DisplayTimestampMs = marker.Event.TimestampMs;
        if (marker.IsSelected)
            EditTimestampText = TimelineMath.FormatTimestamp(marker.Event.TimestampMs);
    }

    /// <summary>
    /// Finaliza o arrasto: persiste o novo timestamp. Se for rejeitado, o marcador volta ao lugar.
    /// </summary>
    public async Task<bool> CommitMoveAsync(Guid eventId, long timestampMs)
    {
        var ok = await MoveEventTimestampAsync(eventId, timestampMs);
        if (!ok) CancelPreview(eventId);
        return ok;
    }

    #endregion

    #region Operações persistidas

    /// <summary>
    /// Cria um novo evento no instante informado (clique em área vazia da trilha).
    /// O preset inicial copia o do evento imediatamente anterior, para que inserir um marcador
    /// durante a reprodução não provoque uma troca de som inesperada; depois o usuário ajusta.
    /// </summary>
    public async Task<bool> AddEventAtTimestampAsync(long timestampMs)
    {
        if (_owner.CurrentTrack is not { } track)
        {
            StatusMessage = Loc.T("Timeline_SelectTrackFirst");
            return false;
        }

        var ms = TimelineMath.ClampTimestamp(timestampMs, TotalDurationMs);

        if (FindConflict(ms, ignoreId: null) is { } conflict)
        {
            StatusMessage = $"Já existe um marcador em {TimelineMath.FormatTimestamp(conflict.TimestampMs)}.";
            return false;
        }

        var previous = _owner.Events
            .Where(e => e.TimestampMs <= ms)
            .OrderBy(e => e.TimestampMs)
            .LastOrDefault();
        var bank = previous?.Bank ?? 1;
        var position = previous?.Position ?? 1;

        var newEvent = new MappingEvent(Guid.NewGuid(), track.Id, ms, MidiActionType.ProgramChange, bank, position, _owner.CurrentMapId);

        var ok = await PersistAndReloadAsync(
            () => _mappingRepository.AddAsync(newEvent),
            Loc.T("Timeline_MarkerAdded", TimelineMath.FormatPresetCode(bank, position), TimelineMath.FormatTimestamp(ms)));

        if (ok) SelectEvent(newEvent.Id);
        return ok;
    }

    /// <summary>
    /// Altera o timestamp de um evento existente, persistindo e recarregando o SyncEngine.
    /// </summary>
    public async Task<bool> MoveEventTimestampAsync(Guid eventId, long newTimestampMs)
    {
        var ev = FindEvent(eventId);
        if (ev is null)
        {
            StatusMessage = "Marcador não encontrado.";
            return false;
        }

        var ms = TimelineMath.ClampTimestamp(newTimestampMs, TotalDurationMs);
        if (ms == ev.TimestampMs)
            return true; // nada mudou

        if (!ValidateMove(ev, ms))
            return false;

        var updated = CopyWith(ev, timestampMs: ms);
        return await PersistAndReloadAsync(
            () => _mappingRepository.UpdateAsync(updated),
            Loc.T("Timeline_MarkerMoved", TimelineMath.FormatPresetCode(ev.Bank, ev.Position), TimelineMath.FormatTimestamp(ms)));
    }

    /// <summary>
    /// Ajuste fino do marcador selecionado: soma <paramref name="deltaMs"/> (positivo ou negativo)
    /// ao timestamp e persiste, respeitando limites, colisões e a proteção do preset de 00:00.
    /// </summary>
    public async Task<bool> NudgeSelectedEventAsync(long deltaMs)
    {
        if (SelectedEvent is not { } ev)
        {
            StatusMessage = Loc.T("Timeline_SelectForNudge");
            return false;
        }

        if (deltaMs == 0) return true;

        var target = TimelineMath.ClampTimestamp(ev.TimestampMs + deltaMs, TotalDurationMs);
        if (target == ev.TimestampMs)
        {
            StatusMessage = deltaMs < 0 ? Loc.T("Timeline_AtStart") : Loc.T("Timeline_AtEnd");
            return false;
        }

        return await MoveEventTimestampAsync(ev.Id, target);
    }

    private static long ParseDelta(object? parameter) => parameter switch
    {
        long l => l,
        int i => i,
        string s when long.TryParse(s, System.Globalization.NumberStyles.AllowLeadingSign,
            System.Globalization.CultureInfo.InvariantCulture, out var v) => v,
        _ => 0
    };

    /// <summary>
    /// Altera Banco/Posição de um evento existente.
    /// </summary>
    public async Task<bool> UpdateEventPresetAsync(Guid eventId, int bank, int position)
    {
        var ev = FindEvent(eventId);
        if (ev is null)
        {
            StatusMessage = "Marcador não encontrado.";
            return false;
        }

        if (!ValidatePreset(bank, position))
            return false;

        if (ev.Bank == bank && ev.Position == position)
            return true;

        var updated = CopyWith(ev, bank: bank, position: position);
        return await PersistAndReloadAsync(
            () => _mappingRepository.UpdateAsync(updated),
            Loc.T("Timeline_PresetChanged", TimelineMath.FormatPresetCode(bank, position)));
    }

    /// <summary>
    /// Aplica de uma vez as edições do painel (Banco, Posição e tempo exato) ao marcador selecionado.
    /// </summary>
    public async Task<bool> ApplySelectedEditsAsync()
    {
        if (SelectedEvent is not { } ev)
        {
            StatusMessage = "Nenhum marcador selecionado.";
            return false;
        }

        if (!TimelineMath.TryParseTimestamp(EditTimestampText, out var parsedMs))
        {
            StatusMessage = Loc.T("Timeline_InvalidTime");
            return false;
        }

        if (!ValidatePreset(EditBank, EditPosition))
            return false;

        var ms = TimelineMath.ClampTimestamp(parsedMs, TotalDurationMs);
        var timeChanged = ms != ev.TimestampMs;
        var presetChanged = ev.Bank != EditBank || ev.Position != EditPosition;

        if (!timeChanged && !presetChanged)
        {
            LoadEditFieldsFromSelection(); // normaliza o texto exibido
            StatusMessage = Loc.T("Timeline_NoChanges");
            return true;
        }

        if (timeChanged && !ValidateMove(ev, ms))
            return false;

        var updated = CopyWith(ev, timestampMs: ms, bank: EditBank, position: EditPosition);
        return await PersistAndReloadAsync(
            () => _mappingRepository.UpdateAsync(updated),
            Loc.T("Timeline_MarkerUpdated", TimelineMath.FormatPresetCode(EditBank, EditPosition), TimelineMath.FormatTimestamp(ms)));
    }

    /// <summary>
    /// Remove o marcador selecionado (botão Excluir ou tecla Delete).
    /// </summary>
    public async Task<bool> DeleteSelectedEventAsync()
    {
        if (SelectedEvent is not { } ev)
        {
            StatusMessage = "Nenhum marcador selecionado.";
            return false;
        }

        if (!ConfirmInitialPresetLoss(ev, newTimestampMs: null))
        {
            StatusMessage = Loc.T("Timeline_DeleteCancelled");
            return false;
        }

        var code = TimelineMath.FormatPresetCode(ev.Bank, ev.Position);
        var ok = await PersistAndReloadAsync(
            () => _mappingRepository.DeleteAsync(ev.Id),
            Loc.T("Timeline_MarkerDeleted", code, TimelineMath.FormatTimestamp(ev.TimestampMs)));

        if (ok) SelectEvent(null);
        return ok;
    }

    #endregion

    #region Regras

    private MappingEvent? FindEvent(Guid eventId) => _owner.Events.FirstOrDefault(e => e.Id == eventId);

    private MappingEvent? FindConflict(long timestampMs, Guid? ignoreId) =>
        _owner.Events.FirstOrDefault(e =>
            e.Id != ignoreId && Math.Abs(e.TimestampMs - timestampMs) < MinEventSpacingMs);

    private bool ValidatePreset(int bank, int position)
    {
        if (bank is < 1 or > 9 || position is < 1 or > 4)
        {
            StatusMessage = Loc.T("Timeline_InvalidPreset");
            return false;
        }
        return true;
    }

    private bool ValidateMove(MappingEvent ev, long newTimestampMs)
    {
        if (FindConflict(newTimestampMs, ignoreId: ev.Id) is { } conflict)
        {
            StatusMessage = $"Já existe um marcador em {TimelineMath.FormatTimestamp(conflict.TimestampMs)}.";
            return false;
        }

        if (!ConfirmInitialPresetLoss(ev, newTimestampMs))
        {
            StatusMessage = Loc.T("Timeline_MoveCancelled");
            return false;
        }

        return true;
    }

    /// <summary>
    /// O modo Automático exige um preset em 00:00. Se a alteração remover o único evento em 00:00
    /// enquanto o modo Automático estiver ativo, pede confirmação ao usuário: confirmando,
    /// o SyncEngine rebaixa a faixa para Ensaio (sem envio de MIDI).
    /// </summary>
    private bool ConfirmInitialPresetLoss(MappingEvent ev, long? newTimestampMs)
    {
        var removesInitial = ev.TimestampMs == 0 && (newTimestampMs is null || newTimestampMs > 0);
        if (!removesInitial) return true;

        var hasAnotherInitial = _owner.Events.Any(e => e.Id != ev.Id && e.TimestampMs == 0);
        if (hasAnotherInitial || _owner.CurrentMode != SyncMode.Automatic) return true;

        return _interactionService.Confirm(
            Loc.T("Timeline_InitialTitle"),
            Loc.T(newTimestampMs is null ? "Timeline_InitialDeleteConfirm" : "Timeline_InitialMoveConfirm"));
    }

    private static MappingEvent CopyWith(MappingEvent ev, long? timestampMs = null, int? bank = null, int? position = null) =>
        new(ev.Id, ev.TrackId, timestampMs ?? ev.TimestampMs, ev.ActionType, bank ?? ev.Bank, position ?? ev.Position, ev.MapId);

    private async Task<bool> PersistAndReloadAsync(Func<Task> persist, string successMessage)
    {
        var modeBefore = _owner.CurrentMode;
        try
        {
            await persist();
            await _owner.ReloadMappingsAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = Loc.T("Timeline_SaveError", ex.Message);
            return false;
        }

        StatusMessage = modeBefore == SyncMode.Automatic && _owner.CurrentMode != SyncMode.Automatic
            ? Loc.T("Timeline_ModeChanged", successMessage, Loc.SyncModeName(_owner.CurrentMode))
            : successMessage;
        return true;
    }

    #endregion

    #region Sincronização com Owner / Player

    private void RebuildMarkers()
    {
        Markers.Clear();
        foreach (var ev in _owner.Events.OrderBy(e => e.TimestampMs))
        {
            Markers.Add(new TimelineMarkerViewModel(ev)
            {
                IsSelected = ev.Id == _selectedEventId,
                IsActive = ev.Id == _activeEventId
            });
        }

        // A seleção sobrevive ao recarregamento (mesmo Id); se o evento sumiu, limpa.
        if (_selectedEventId is { } id && Markers.All(m => m.Id != id))
            _selectedEventId = null;

        LoadEditFieldsFromSelection();
        RaiseSelectionChanged();
        RefreshActiveMarker();
        EnsureWaveformForMap();
        OnPropertyChanged(nameof(FollowsBacking));
        OnPropertyChanged(nameof(PositionMs));
        OnPropertyChanged(nameof(TotalDurationMs));
        OnPropertyChanged(nameof(MarkersSummary));
    }

    /// <summary>Mostra a forma de onda certa para o mapa em uso: a da backing ou a da música.</summary>
    private void EnsureWaveformForMap()
    {
        if (FollowsBacking && _playerViewModel.CurrentBacking is { } backing)
        {
            if (_waveformKey != $"backing:{backing.FilePath}")
                _ = LoadBackingWaveformAsync(backing.FilePath);
        }
        else if (_owner.CurrentTrack is { } track && _waveformKey != $"track:{track.Id}")
        {
            _ = LoadWaveformAsync(track);
        }
    }

    private void RefreshActiveMarker()
    {
        var activeId = _owner.StateSnapshot?.ActiveEvent?.Id;
        if (activeId == _activeEventId && Markers.All(m => m.IsActive == (m.Id == activeId)))
            return;

        _activeEventId = activeId;
        foreach (var marker in Markers)
            marker.IsActive = marker.Id == activeId;
    }

    private void OnOwnerPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(SyncMappingViewModel.StateSnapshot):
                RefreshActiveMarker();
                break;
            case nameof(SyncMappingViewModel.CurrentTrack):
                _selectedEventId = null;
                _ = LoadWaveformAsync(_owner.CurrentTrack);
                OnPropertyChanged(nameof(HasTrack));
                OnPropertyChanged(nameof(TotalDurationMs));
                RaiseSelectionChanged();
                break;
        }
    }

    private void OnPlayerPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(PlayerViewModel.CurrentPositionMs):
                OnPropertyChanged(nameof(PositionMs));
                break;
            case nameof(PlayerViewModel.TotalDurationMs):
                OnPropertyChanged(nameof(TotalDurationMs));
                break;
            case nameof(PlayerViewModel.BackingOffsetMs):
                // Num mapa da backing o offset só move o playhead (os marcadores seguem a backing).
                OnPropertyChanged(nameof(PositionMs));
                OnPropertyChanged(nameof(TotalDurationMs));
                break;
        }
    }

    #endregion
}
