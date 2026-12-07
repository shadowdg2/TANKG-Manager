using System.Collections.ObjectModel;
using System.ComponentModel;
using TANKGManager.Core.Models;
using TANKGManager.Core.Repositories;
using TANKGManager.Core.Services;
using TANKGManager.Core.ViewModels;

namespace TANKGManager.Core.ViewModels;

public sealed class SyncMappingViewModel : ViewModelBase
{
    private readonly IAudioEngine _audioEngine;
    private readonly ISyncEngine _syncEngine;
    private readonly IMappingRepository _mappingRepository;
    private readonly IUserInteractionService _interactionService;
    private readonly PlayerViewModel _playerViewModel;
    private Track? _currentTrack;
    private SyncMode _currentMode;
    private SyncStateSnapshot? _stateSnapshot;

    public ObservableCollection<MappingEvent> Events { get; } = [];

    public IEnumerable<SyncMode> SyncModes => Enum.GetValues<SyncMode>();

    public Track? CurrentTrack
    {
        get => _currentTrack;
        set
        {
            if (SetProperty(ref _currentTrack, value))
            {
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
                _syncEngine.SetMode(value, _audioEngine.CurrentPositionMs, _audioEngine.State == PlaybackState.Playing);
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

    public SyncMappingViewModel(IAudioEngine audioEngine, ISyncEngine syncEngine, IMappingRepository mappingRepository, IUserInteractionService interactionService, PlayerViewModel playerViewModel, IWaveformService? waveformService = null)
    {
        _audioEngine = audioEngine ?? throw new ArgumentNullException(nameof(audioEngine));
        _syncEngine = syncEngine ?? throw new ArgumentNullException(nameof(syncEngine));
        _mappingRepository = mappingRepository ?? throw new ArgumentNullException(nameof(mappingRepository));
        _interactionService = interactionService ?? throw new ArgumentNullException(nameof(interactionService));
        _playerViewModel = playerViewModel ?? throw new ArgumentNullException(nameof(playerViewModel));
        _currentMode = _syncEngine.CurrentMode;

        _playerViewModel.PropertyChanged += OnPlayerPropertyChanged;

        CaptureQuickTimestampCommand = new AsyncRelayCommand(CaptureQuickTimestampAsync);
        AddInitialPresetCommand = new AsyncRelayCommand(AddInitialPresetAsync);
        DeleteEventCommand = new AsyncRelayCommand(p => DeleteEventAsync((MappingEvent?)p));

        Timeline = new TimelineEditorViewModel(this, _mappingRepository, _interactionService, _playerViewModel, waveformService);
    }

    /// <summary>
    /// Recarrega os mapeamentos da faixa atual (repositório → SyncEngine → coleção Events).
    /// Usado após qualquer alteração persistida (Quick Mapping ou Timeline Editor).
    /// </summary>
    public Task ReloadMappingsAsync() => LoadTrackMappingsAsync(CurrentTrack?.Id ?? Guid.Empty);

    public void UpdateSyncPosition()
    {
        _syncEngine.UpdatePosition(_audioEngine.CurrentPositionMs);
        UpdateSnapshot();
    }

    private void OnPlayerPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PlayerViewModel.CurrentTrack))
        {
            CurrentTrack = _playerViewModel.CurrentTrack;
        }
    }

    private async Task LoadTrackMappingsAsync(Guid trackId)
    {
        Events.Clear();
        if (trackId == Guid.Empty)
        {
            MappingsReloaded?.Invoke(this, EventArgs.Empty);
            return;
        }

        await _syncEngine.LoadTrackMappingsAsync(trackId);
        var mappings = await _mappingRepository.GetByTrackIdAsync(trackId);
        foreach (var m in mappings.OrderBy(m => m.TimestampMs))
        {
            Events.Add(m);
        }
        
        // Avaliar posição atual imediatamente após recarregar mapeamentos
        // para que o preset recém-adicionado seja enviado se estiver na posição atual
        _syncEngine.UpdatePosition(_audioEngine.CurrentPositionMs);

        // O SyncEngine pode ter rebaixado Automatic → Rehearsal (ex.: preset de 00:00 removido/movido).
        // Mantém o ComboBox de modo coerente com o estado real do motor.
        if (_currentMode != _syncEngine.CurrentMode)
        {
            _currentMode = _syncEngine.CurrentMode;
            OnPropertyChanged(nameof(CurrentMode));
        }

        UpdateSnapshot();
        MappingsReloaded?.Invoke(this, EventArgs.Empty);
    }

    private void UpdateSnapshot()
    {
        StateSnapshot = _syncEngine.GetStateSnapshot();
        OnPropertyChanged(nameof(StateSnapshot));
    }

    private async Task CaptureQuickTimestampAsync()
    {
        if (CurrentTrack == null) return;
        var pos = _audioEngine.CurrentPositionMs;
        // Evitar duplicata
        if (Events.Any(e => Math.Abs(e.TimestampMs - pos) < 50)) return;

        var selection = _interactionService.PromptForBankAndPosition(
            "Quick Mapping - Escolher Preset",
            $"Capturar timestamp em {FormatTime(pos)}.\nSelecione o Banco e a Posição do preset:",
            initialBank: 1,
            initialPosition: 1);

        if (selection is null) return; // Usuário cancelou

        var (bank, position) = selection.Value;
        var newEvent = new MappingEvent(Guid.NewGuid(), CurrentTrack.Id, pos, MidiActionType.ProgramChange, bank, position);
        await _mappingRepository.AddAsync(newEvent);
        await LoadTrackMappingsAsync(CurrentTrack.Id);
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

        var newEvent = new MappingEvent(Guid.NewGuid(), CurrentTrack.Id, 0, MidiActionType.ProgramChange, 1, 1);
        await _mappingRepository.AddAsync(newEvent);
        await LoadTrackMappingsAsync(CurrentTrack.Id);
    }

    private async Task DeleteEventAsync(MappingEvent? mappingEvent)
    {
        if (mappingEvent == null || CurrentTrack == null) return;
        await _mappingRepository.DeleteAsync(mappingEvent.Id);
        await LoadTrackMappingsAsync(CurrentTrack.Id);
    }
}
