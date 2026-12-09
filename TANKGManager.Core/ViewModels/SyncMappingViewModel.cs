using TANKGManager.Core.Utils;
using TANKGManager.Core.Exceptions;
using System.Collections.ObjectModel;
using System.ComponentModel;
using TANKGManager.Core.Models;
using TANKGManager.Core.Repositories;
using TANKGManager.Core.Services;
using TANKGManager.Core.ViewModels;
using TANKGManager.Core.Localization;

namespace TANKGManager.Core.ViewModels;

public sealed class SyncMappingViewModel : ViewModelBase
{
    private readonly IAudioEngine _audioEngine;
    private readonly ISyncEngine _syncEngine;
    private readonly IMappingRepository _mappingRepository;
    private readonly IUserInteractionService _interactionService;
    private readonly PlayerViewModel _playerViewModel;
    private readonly IPresetMapRepository? _presetMapRepository;
    private readonly SemaphoreSlim _loadGate = new(1, 1);
    private PresetMap? _selectedMap;
    private bool _isSettingMaps;
    private AudioSourceMode _loadedSource;
    private Track? _currentTrack;
    private SyncMode _currentMode;
    private SyncStateSnapshot? _stateSnapshot;

    public ObservableCollection<MappingEvent> Events { get; } = [];

    /// <summary>Mapas de presets da música atual ("Base", "Solo"...).</summary>
    public ObservableCollection<PresetMap> Maps { get; } = [];

    /// <summary>
    /// Mapa em uso: é o que aparece na timeline e o que a sincronização envia para a pedaleira.
    /// Escolher outro pela lista salva a escolha na música.
    /// </summary>
    public PresetMap? SelectedMap
    {
        get => _selectedMap;
        set
        {
            if (value is null || _isSettingMaps || value.Id == _selectedMap?.Id)
                return;
            _ = ChooseMapAsync(value);
        }
    }

    /// <summary>Id do mapa em uso (novos marcadores entram nele).</summary>
    public Guid? CurrentMapId => _selectedMap?.Id;

    /// <summary>Chave do player que decide quais mapas podem tocar (Backing só se a música tiver backing).</summary>
    public AudioSourceMode CurrentSource =>
        _playerViewModel.HasBacking && _playerViewModel.IsBackingSelected ? AudioSourceMode.Backing : AudioSourceMode.Original;

    /// <summary>O mapa em uso segue o tempo da backing (a timeline e o MIDI usam o tempo dela).</summary>
    public bool SelectedMapFollowsBacking => _selectedMap?.FollowsBacking == true;

    /// <summary>Posição do áudio no tempo do mapa em uso (na backing = original + offset).</summary>
    public long MapPositionMs => ToMapTime(_audioEngine.CurrentPositionMs);

    /// <summary>Converte um instante da original para o tempo do mapa em uso.</summary>
    public long ToMapTime(long originalMs) =>
        PresetMapMath.ToMapTime(originalMs, SelectedMapFollowsBacking, _playerViewModel.BackingOffsetMs);

    public AsyncRelayCommand CreateBackingMapCommand { get; }

    public bool HasMaps => _presetMapRepository is not null && CurrentTrack is not null;

    public AsyncRelayCommand NewMapCommand { get; }
    public AsyncRelayCommand DuplicateMapCommand { get; }
    public AsyncRelayCommand RenameMapCommand { get; }
    public AsyncRelayCommand DeleteMapCommand { get; }

    public IEnumerable<SyncMode> SyncModes => Enum.GetValues<SyncMode>();

    public Track? CurrentTrack
    {
        get => _currentTrack;
        set
        {
            if (SetProperty(ref _currentTrack, value))
            {
                OnPropertyChanged(nameof(HasMaps));
                RaiseMapCommandsChanged();
                _ = LoadTrackMappingsAsync(value?.Id ?? Guid.Empty);
            }
        }
    }

    public SyncMode CurrentMode
    {
        get => _currentMode;
        set
        {
            if (SetProperty(ref _currentMode, value))
            {
                _syncEngine.SetMode(value, MapPositionMs, _audioEngine.State == PlaybackState.Playing);
                UpdateSnapshot();
            }
        }
    }

    public SyncStateSnapshot? StateSnapshot
    {
        get => _stateSnapshot;
        private set => SetProperty(ref _stateSnapshot, value);
    }

    public AsyncRelayCommand CaptureQuickTimestampCommand { get; }
    public AsyncRelayCommand AddInitialPresetCommand { get; }
    public AsyncRelayCommand DeleteEventCommand { get; }

    /// <summary>
    /// Editor visual da linha do tempo. Opera sobre os mesmos <see cref="Events"/>,
    /// o mesmo repositório e o mesmo <see cref="ISyncEngine"/> usados pelo Quick Mapping.
    /// </summary>
    public TimelineEditorViewModel Timeline { get; }

    /// <summary>
    /// Disparado sempre que o mapeamento da faixa atual termina de ser recarregado.
    /// </summary>
    public event EventHandler? MappingsReloaded;

    public SyncMappingViewModel(IAudioEngine audioEngine, ISyncEngine syncEngine, IMappingRepository mappingRepository, IUserInteractionService interactionService, PlayerViewModel playerViewModel, IWaveformService? waveformService = null, IPresetMapRepository? presetMapRepository = null)
    {
        _audioEngine = audioEngine ?? throw new ArgumentNullException(nameof(audioEngine));
        _syncEngine = syncEngine ?? throw new ArgumentNullException(nameof(syncEngine));
        _mappingRepository = mappingRepository ?? throw new ArgumentNullException(nameof(mappingRepository));
        _interactionService = interactionService ?? throw new ArgumentNullException(nameof(interactionService));
        _playerViewModel = playerViewModel ?? throw new ArgumentNullException(nameof(playerViewModel));
        _presetMapRepository = presetMapRepository;
        _currentMode = _syncEngine.CurrentMode;

        _playerViewModel.PropertyChanged += OnPlayerPropertyChanged;

        CaptureQuickTimestampCommand = new AsyncRelayCommand(CaptureQuickTimestampAsync);
        AddInitialPresetCommand = new AsyncRelayCommand(AddInitialPresetAsync);
        DeleteEventCommand = new AsyncRelayCommand(p => DeleteEventAsync((MappingEvent?)p));
        NewMapCommand = new AsyncRelayCommand(() => CreateMapAsync(copyCurrent: false), () => HasMaps);
        DuplicateMapCommand = new AsyncRelayCommand(() => CreateMapAsync(copyCurrent: true), () => HasMaps && _selectedMap is not null);
        RenameMapCommand = new AsyncRelayCommand(RenameMapAsync, () => HasMaps && _selectedMap is not null);
        DeleteMapCommand = new AsyncRelayCommand(DeleteMapAsync, () => HasMaps && Maps.Count > 1);
        CreateBackingMapCommand = new AsyncRelayCommand(CreateBackingMapAsync, () => HasMaps && _playerViewModel.HasBacking && _selectedMap is not null);

        Timeline = new TimelineEditorViewModel(this, _mappingRepository, _interactionService, _playerViewModel, waveformService);
    }

    /// <summary>
    /// Recarrega os mapeamentos da faixa atual (repositório → SyncEngine → coleção Events).
    /// Usado após qualquer alteração persistida (Quick Mapping ou Timeline Editor).
    /// </summary>
    public Task ReloadMappingsAsync() => LoadTrackMappingsAsync(CurrentTrack?.Id ?? Guid.Empty, keepSelectedMap: true);

    public void UpdateSyncPosition()
    {
        _syncEngine.UpdatePosition(MapPositionMs);
        UpdateSnapshot();
    }

    private void OnPlayerPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PlayerViewModel.CurrentTrack))
        {
            CurrentTrack = _playerViewModel.CurrentTrack;
        }
        else if (e.PropertyName is nameof(PlayerViewModel.IsBackingSelected) or nameof(PlayerViewModel.HasBacking))
        {
            // Chave Original/Backing mudou (ou a backing foi vinculada/removida): outro mapa pode valer.
            // (O player também avisa isso ao mudar só o volume da backing: aí nada muda.)
            CreateBackingMapCommand.RaiseCanExecuteChanged();
            if (CurrentTrack is not null && CurrentSource != _loadedSource)
                _ = LoadTrackMappingsAsync(CurrentTrack.Id);
        }
        else if (e.PropertyName == nameof(PlayerViewModel.BackingOffsetMs))
        {
            OnPropertyChanged(nameof(MapPositionMs));
        }
        else if (e.PropertyName == nameof(PlayerViewModel.QueuePresetMapName) && CurrentTrack is not null)
        {
            // A setlist passou a pedir outro mapa (ou a fila deixou de ser de setlist).
            _ = LoadTrackMappingsAsync(CurrentTrack.Id);
        }
    }

    /// <summary>
    /// Recarrega mapas e eventos (repositório → SyncEngine → coleções). Com
    /// <paramref name="mapId"/>, fica nesse mapa; senão escolhe o pedido pela setlist ou o ativo da
    /// música; com <paramref name="keepSelectedMap"/>, fica no mapa em uso (lido já dentro da fila,
    /// depois das cargas anteriores). As cargas rodam uma de cada vez: a última pedida é a que vale.
    /// </summary>
    private async Task LoadTrackMappingsAsync(Guid trackId, Guid? mapId = null, bool keepSelectedMap = false)
    {
        await _loadGate.WaitAsync();
        try
        {
            if (mapId is null && keepSelectedMap)
                mapId = _selectedMap?.Id;

            if (trackId == Guid.Empty)
            {
                Events.Clear();
                SetMaps([], null);
                MappingsReloaded?.Invoke(this, EventArgs.Empty);
                return;
            }

            IReadOnlyList<PresetMap> maps = [];
            PresetMap? map = null;
            if (_presetMapRepository is not null)
            {
                var source = CurrentSource;
                _loadedSource = source;
                maps = PresetMap.CandidatesFor(await _presetMapRepository.EnsureMapsAsync(trackId), source);
                map = (mapId is { } id ? maps.FirstOrDefault(m => m.Id == id) : null)
                      ?? PresetMap.ChooseForPlayback(maps, _playerViewModel.QueuePresetMapName, source);
            }

            IReadOnlyList<MappingEvent> mappings;
            if (map is not null)
            {
                await _syncEngine.LoadMapAsync(trackId, map.Id);
                mappings = await _mappingRepository.GetByMapIdAsync(map.Id);
            }
            else
            {
                await _syncEngine.LoadTrackMappingsAsync(trackId);
                mappings = await _mappingRepository.GetByTrackIdAsync(trackId);
            }

            SetMaps(maps, map);
            Events.Clear();
            foreach (var m in mappings.OrderBy(m => m.TimestampMs))
            {
                Events.Add(m);
            }

            // Avaliar posição atual imediatamente após recarregar mapeamentos
            // para que o preset recém-adicionado seja enviado se estiver na posição atual
            _syncEngine.UpdatePosition(MapPositionMs);

            // O SyncEngine pode ter rebaixado Automatic → Rehearsal (ex.: preset de 00:00 removido/movido,
            // ou um mapa novo ainda vazio). Mantém o ComboBox de modo coerente com o estado real do motor.
            if (_currentMode != _syncEngine.CurrentMode)
            {
                _currentMode = _syncEngine.CurrentMode;
                OnPropertyChanged(nameof(CurrentMode));
            }

            UpdateSnapshot();
            MappingsReloaded?.Invoke(this, EventArgs.Empty);
        }
        finally
        {
            _loadGate.Release();
        }
    }

    private void SetMaps(IReadOnlyList<PresetMap> maps, PresetMap? selected)
    {
        _isSettingMaps = true;
        try
        {
            Maps.Clear();
            foreach (var m in maps) Maps.Add(m);
            _selectedMap = selected is null ? null : Maps.FirstOrDefault(m => m.Id == selected.Id);
            OnPropertyChanged(nameof(SelectedMap));
            OnPropertyChanged(nameof(CurrentMapId));
            OnPropertyChanged(nameof(SelectedMapFollowsBacking));
            OnPropertyChanged(nameof(MapPositionMs));
        }
        finally
        {
            _isSettingMaps = false;
        }
        RaiseMapCommandsChanged();
    }

    private void RaiseMapCommandsChanged()
    {
        NewMapCommand.RaiseCanExecuteChanged();
        DuplicateMapCommand.RaiseCanExecuteChanged();
        RenameMapCommand.RaiseCanExecuteChanged();
        DeleteMapCommand.RaiseCanExecuteChanged();
        CreateBackingMapCommand.RaiseCanExecuteChanged();
    }

    #region Mapas de presets

    /// <summary>Usuário escolheu outro mapa na lista: passa a tocar e fica salvo na música.</summary>
    public async Task ChooseMapAsync(PresetMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        if (_presetMapRepository is null || CurrentTrack is not { } track || map.TrackId != track.Id)
            return;
        await RunMapActionAsync(async () =>
        {
            await _presetMapRepository.SetActiveAsync(map.Id, CurrentSource);
            await LoadTrackMappingsAsync(track.Id, map.Id);
        });
    }

    /// <summary>
    /// Cria um mapa que segue o tempo da backing a partir do mapa em uso, já deslocado pelo offset
    /// atual: o usuário só corrige os pontos que saíram do lugar. Ele passa a tocar com a chave em Backing.
    /// </summary>
    public async Task CreateBackingMapAsync()
    {
        if (_presetMapRepository is null || CurrentTrack is not { } track || _selectedMap is not { } source)
            return;
        if (!_playerViewModel.HasBacking)
        {
            _interactionService.ShowError(Loc.T("Dlg_PresetMapErrorTitle"), Loc.T("Err_PresetMapNoBacking"));
            return;
        }

        var offset = _playerViewModel.BackingOffsetMs;
        var name = _interactionService.PromptForText(
            Loc.T("Dlg_PresetMapBackingTitle"),
            Loc.T("Dlg_PresetMapBackingPrompt", source.Name, PlayerViewModel.FormatOffset(offset)),
            Loc.T("PresetMap_BackingName", source.Name));
        if (string.IsNullOrWhiteSpace(name))
            return;

        await RunMapActionAsync(async () =>
        {
            var created = await _presetMapRepository.CreateBackingCopyAsync(track.Id, name, source.Id, offset);
            if (CurrentSource == AudioSourceMode.Backing)
            {
                await LoadTrackMappingsAsync(track.Id, created.Id);
            }
            else
            {
                // Com a chave em Original ele não toca nem aparece: avisa onde encontrá-lo.
                _interactionService.ShowInfo(Loc.T("Dlg_PresetMapBackingTitle"), Loc.T("Dlg_PresetMapBackingCreated", created.Name));
            }
        });
    }

    /// <summary>Novo mapa vazio, ou cópia do mapa atual (caminho rápido para criar o "Solo" a partir da "Base").</summary>
    public async Task CreateMapAsync(bool copyCurrent)
    {
        if (_presetMapRepository is null || CurrentTrack is not { } track)
            return;
        var source = copyCurrent ? _selectedMap : null;
        if (copyCurrent && source is null)
            return;

        var name = _interactionService.PromptForText(
            Loc.T(copyCurrent ? "Dlg_PresetMapDuplicateTitle" : "Dlg_PresetMapNewTitle"),
            copyCurrent ? Loc.T("Dlg_PresetMapDuplicatePrompt", source!.Name) : Loc.T("Dlg_PresetMapNewPrompt"),
            copyCurrent ? Loc.T("PresetMap_CopyName", source!.Name) : string.Empty);
        if (string.IsNullOrWhiteSpace(name))
            return;

        await RunMapActionAsync(async () =>
        {
            var created = await _presetMapRepository.CreateAsync(track.Id, name, source?.Id);
            await _presetMapRepository.SetActiveAsync(created.Id, created.FollowsBacking ? AudioSourceMode.Backing : CurrentSource);
            await LoadTrackMappingsAsync(track.Id, created.Id);
        });
    }

    public async Task RenameMapAsync()
    {
        if (_presetMapRepository is null || CurrentTrack is not { } track || _selectedMap is not { } map)
            return;
        var name = _interactionService.PromptForText(Loc.T("Dlg_PresetMapRenameTitle"), Loc.T("Dlg_PresetMapRenamePrompt", map.Name), map.Name);
        if (string.IsNullOrWhiteSpace(name) || name.Trim() == map.Name)
            return;

        await RunMapActionAsync(async () =>
        {
            await _presetMapRepository.RenameAsync(map.Id, name);
            await LoadTrackMappingsAsync(track.Id, map.Id);
        });
    }

    public async Task DeleteMapAsync()
    {
        if (_presetMapRepository is null || CurrentTrack is not { } track || _selectedMap is not { } map || Maps.Count <= 1)
            return;
        if (!_interactionService.Confirm(Loc.T("Dlg_PresetMapDeleteTitle"), Loc.T("Dlg_PresetMapDeleteText", map.Name, Events.Count)))
            return;

        await RunMapActionAsync(async () =>
        {
            await _presetMapRepository.DeleteAsync(map.Id);
            await LoadTrackMappingsAsync(track.Id);
        });
    }

    /// <summary>Erros esperados (nome repetido, vazio ou longo demais) viram mensagem, não exceção.</summary>
    private async Task RunMapActionAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception ex) when (ex is DuplicateEntityException or ArgumentException or InvalidOperationException or EntityNotFoundException)
        {
            _interactionService.ShowError(Loc.T("Dlg_PresetMapErrorTitle"), ex.Message);
        }
    }

    #endregion

    private void UpdateSnapshot()
    {
        StateSnapshot = _syncEngine.GetStateSnapshot();
        OnPropertyChanged(nameof(StateSnapshot));
    }

    public async Task CaptureQuickTimestampAsync()
    {
        if (CurrentTrack == null) return;
        var pos = MapPositionMs;
        // Evitar duplicata
        if (Events.Any(e => Math.Abs(e.TimestampMs - pos) < 50)) return;

        var selection = _interactionService.PromptForBankAndPosition(
            Loc.T("Dlg_QuickMapTitle"),
            Loc.T("Dlg_QuickMapText", FormatTime(pos)),
            initialBank: 1,
            initialPosition: 1);

        if (selection is null) return; // Usuário cancelou

        var (bank, position) = selection.Value;
        var newEvent = new MappingEvent(Guid.NewGuid(), CurrentTrack.Id, pos, MidiActionType.ProgramChange, bank, position, CurrentMapId);
        await _mappingRepository.AddAsync(newEvent);
        await ReloadMappingsAsync();
    }

    private static string FormatTime(long ms)
    {
        var ts = TimeSpan.FromMilliseconds(Math.Max(0, ms));
        return $"{(int)ts.TotalMinutes:00}:{ts.Seconds:00}.{ts.Milliseconds / 10:00}";
    }

    private async Task AddInitialPresetAsync()
    {
        if (CurrentTrack == null) return;
        // Verificar se já existe
        if (Events.Any(e => e.TimestampMs == 0)) return;

        var newEvent = new MappingEvent(Guid.NewGuid(), CurrentTrack.Id, 0, MidiActionType.ProgramChange, 1, 1, CurrentMapId);
        await _mappingRepository.AddAsync(newEvent);
        await ReloadMappingsAsync();
    }

    private async Task DeleteEventAsync(MappingEvent? mappingEvent)
    {
        if (mappingEvent == null || CurrentTrack == null) return;
        await _mappingRepository.DeleteAsync(mappingEvent.Id);
        await ReloadMappingsAsync();
    }
}
