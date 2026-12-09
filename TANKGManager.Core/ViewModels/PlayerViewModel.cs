using System.Collections.ObjectModel;
using TANKGManager.Core.Models;
using TANKGManager.Core.Services;
using TANKGManager.Core.Utils;
using TANKGManager.Core.Localization;

namespace TANKGManager.Core.ViewModels;

/// <summary>
/// ViewModel do reprodutor de áudio, desacoplado de bibliotecas gráficas para facilitar testes unitários.
/// O motor de áudio (IAudioEngine) é a única fonte da verdade (Master Clock).
/// </summary>
public sealed class PlayerViewModel : ViewModelBase, IDisposable
{
    private const int PreviousTrackThresholdMs = 3000;

    private readonly IAudioEngine _audioEngine;
    private readonly List<Track> _queue = [];
    private int _currentQueueIndex = -1;

    private Track? _currentTrack;
    private bool _isPlaying;
    private long _currentPositionMs;
    private long _totalDurationMs;
    private string _formattedCurrentTime = "00:00";
    private string _formattedTotalDuration = "00:00";
    private AudioOutputDevice? _selectedOutputDevice;
    private string _statusMessage = Loc.T("Player_Ready");
    private bool _isSeeking;
    private bool _wasPlayingBeforeSeek;
    private string? _currentAlbumArtPath;
    private float _volumeLevel;
    private string? _outputDescription;
    private readonly IAlbumArtService? _albumArtService;
    private readonly IBackingTrackService? _backingService;
    private readonly SemaphoreSlim _backingSaveGate = new(1, 1);
    private BackingTrack? _currentBacking;
    private bool _listenToBoth;
    private bool _backingSavePending;
    private bool _disposed;

    public ObservableCollection<AudioOutputDevice> OutputDevices { get; } = [];

    public Track? CurrentTrack
    {
        get => _currentTrack;
        private set
        {
            if (SetProperty(ref _currentTrack, value))
            {
                OnPropertyChanged(nameof(Title));
                OnPropertyChanged(nameof(Artist));
                OnPropertyChanged(nameof(Album));
                OnPropertyChanged(nameof(Tuning));
                OnPropertyChanged(nameof(HasTuning));
                OnPropertyChanged(nameof(HasTrack));
                OnPropertyChanged(nameof(CurrentBpmDisplay));
                _ = LoadAlbumArtAsync(value);
            }
        }
    }

    public string Title => CurrentTrack?.Title ?? Loc.T("Player_NoTrack");
    public string Artist => CurrentTrack?.Artist ?? "-";
    public string Album => CurrentTrack?.Album ?? "-";

    /// <summary>Afinação da música tocando (selo no player); null = não definida.</summary>
    public string? Tuning => CurrentTrack?.Tuning;
    public bool HasTuning => Tuning is not null;

    /// <summary>
    /// Dados de uma música mudaram na biblioteca (ex.: afinação): atualiza a música atual e a fila
    /// sem recarregar o áudio.
    /// </summary>
    public void ApplyTrackUpdate(Track updated)
    {
        ArgumentNullException.ThrowIfNull(updated);

        for (var i = 0; i < _queue.Count; i++)
            if (_queue[i].Id == updated.Id) _queue[i] = updated;

        if (_currentTrack?.Id != updated.Id) return;
        _currentTrack = updated;
        OnPropertyChanged(nameof(CurrentTrack));
        OnPropertyChanged(nameof(Tuning));
        OnPropertyChanged(nameof(HasTuning));
        OnPropertyChanged(nameof(CurrentBpmDisplay));
    }
    public bool HasTrack => CurrentTrack is not null;

    /// <summary>
    /// Opções gerais da contagem de um compasso antes do play (Configurações). O app atualiza este
    /// valor ao abrir e a cada Salvar.
    /// </summary>
    public CountInOptions CountInOptions
    {
        get => _countInOptions;
        set
        {
            if (!SetProperty(ref _countInOptions, value ?? CountInOptions.Default)) return;
            OnPropertyChanged(nameof(IsCountInEnabled));
        }
    }

    private CountInOptions _countInOptions = CountInOptions.Default;

    /// <summary>
    /// Interruptor do clique no player: liga/desliga a contagem geral na hora. O app grava a mudança
    /// nas Configurações (evento <see cref="CountInEnabledChanged"/>).
    /// </summary>
    public bool IsCountInEnabled
    {
        get => _countInOptions.Enabled;
        set
        {
            if (_countInOptions.Enabled == value) return;
            CountInOptions = _countInOptions with { Enabled = value };
            StatusMessage = Loc.T(value ? "Player_CountInOn" : "Player_CountInOff");
            CountInEnabledChanged?.Invoke(this, value);
        }
    }

    /// <summary>O usuário mexeu no interruptor do clique (não dispara quando as Configurações mudam).</summary>
    public event EventHandler<bool>? CountInEnabledChanged;

    private bool _showBpm = true;

    /// <summary>Mostrar o BPM ao lado da duração (lista de músicas e player). Vem das Configurações.</summary>
    public bool ShowBpm
    {
        get => _showBpm;
        set
        {
            if (!SetProperty(ref _showBpm, value)) return;
            OnPropertyChanged(nameof(CurrentBpmDisplay));
        }
    }

    /// <summary>"120 BPM" da música atual, se ela tiver BPM e a opção estiver ligada.</summary>
    public string CurrentBpmDisplay => ShowBpm && CurrentTrack?.Bpm is { } bpm ? FormatBpmLabel(bpm) : string.Empty;

    /// <summary>Ex.: "128,5 BPM".</summary>
    public static string FormatBpmLabel(double bpm) => $"{FormatBpm(bpm)} BPM";

    /// <summary>
    /// Começa a tocar a música atual: com um compasso de cliques antes, se a música tiver BPM e a
    /// contagem valer para este momento (<see cref="CountIn.ShouldCountIn"/>); senão, direto.
    /// </summary>
    private void StartPlayback(Track track, CountInTrigger trigger)
    {
        if (CountIn.ShouldCountIn(CountInOptions, track.Bpm, track.CountInMode, trigger))
            _audioEngine.PlayWithCountIn(track.Bpm!.Value, CountIn.BeatsPerBar);
        else
            _audioEngine.Play();
    }

    /// <summary>Capa do álbum da faixa em reprodução (null = sem capa).</summary>
    public string? CurrentAlbumArtPath
    {
        get => _currentAlbumArtPath;
        private set => SetProperty(ref _currentAlbumArtPath, value);
    }

    private async Task LoadAlbumArtAsync(Track? track)
    {
        CurrentAlbumArtPath = null;
        if (track is null || _albumArtService is null) return;

        try
        {
            var path = await _albumArtService.GetAlbumArtPathAsync(track);
            // Descarta o resultado se, enquanto buscava, outra faixa começou a tocar.
            if (ReferenceEquals(CurrentTrack, track))
                CurrentAlbumArtPath = path;
        }
        catch (Exception)
        {
            // Sem capa: o player mostra o espaço reservado.
        }
    }

    public bool IsPlaying
    {
        get => _isPlaying;
        private set => SetProperty(ref _isPlaying, value);
    }

    public long CurrentPositionMs
    {
        get => _currentPositionMs;
        set
        {
            if (SetProperty(ref _currentPositionMs, value))
            {
                FormattedCurrentTime = FormatTime(value);
            }
        }
    }

    public long TotalDurationMs
    {
        get => _totalDurationMs;
        set
        {
            if (SetProperty(ref _totalDurationMs, value))
            {
                FormattedTotalDuration = FormatTime(value);
            }
        }
    }

    public string FormattedCurrentTime
    {
        get => _formattedCurrentTime;
        private set => SetProperty(ref _formattedCurrentTime, value);
    }

    public string FormattedTotalDuration
    {
        get => _formattedTotalDuration;
        private set => SetProperty(ref _formattedTotalDuration, value);
    }

    /// <summary>
    /// Posição da barra de volume (0..1), em escala PERCEPTUAL. O ganho real enviado ao motor
    /// de áudio passa pela curva logarítmica do <see cref="VolumeMath"/>.
    /// </summary>
    public float Volume
    {
        get => _volumeLevel;
        set
        {
            var clamped = float.IsNaN(value) ? 0f : Math.Clamp(value, 0.0f, 1.0f);
            if (Math.Abs(_volumeLevel - clamped) <= 0.0005f) return;

            _volumeLevel = clamped;
            _audioEngine.Volume = VolumeMath.PositionToGain(clamped);
            OnPropertyChanged();
            OnPropertyChanged(nameof(VolumePercent));
        }
    }

    public int VolumePercent => (int)Math.Round(Volume * 100);

    /// <summary>Passo do volume nos atalhos Ctrl + ↑/↓ (5%).</summary>
    public const float VolumeShortcutStep = 0.05f;

    /// <summary>
    /// Executa um atalho de mídia do teclado (8A). Devolve true se fez algo
    /// (a janela então marca a tecla como tratada).
    /// </summary>
    public bool ExecuteShortcut(MediaShortcut shortcut)
    {
        switch (shortcut)
        {
            case MediaShortcut.VolumeUp:
            case MediaShortcut.VolumeDown:
                var step = shortcut == MediaShortcut.VolumeUp ? VolumeShortcutStep : -VolumeShortcutStep;
                // Arredonda para múltiplos de 5% para o número ficar "redondo".
                Volume = (float)(Math.Round((Volume + step) / VolumeShortcutStep) * VolumeShortcutStep);
                return true;
            case MediaShortcut.PlayPause:
                return Run(PlayPauseCommand);
            case MediaShortcut.Next:
                return Run(NextTrackCommand);
            case MediaShortcut.Previous:
                return Run(PreviousTrackCommand);
            default:
                return false;
        }

        static bool Run(System.Windows.Input.ICommand command)
        {
            if (!command.CanExecute(null)) return false;
            command.Execute(null);
            return true;
        }
    }

    public AudioOutputDevice? SelectedOutputDevice
    {
        get => _selectedOutputDevice;
        set
        {
            if (SetProperty(ref _selectedOutputDevice, value))
            {
                _audioEngine.SelectOutputDevice(value?.DeviceId);
            }
        }
    }

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    public bool IsSeeking => _isSeeking;

    public IReadOnlyList<Track> Queue => _queue.AsReadOnly();
    public int CurrentQueueIndex => _currentQueueIndex;

    public AsyncRelayCommand PlayPauseCommand { get; }
    public RelayCommand StopCommand { get; }
    public AsyncRelayCommand NextTrackCommand { get; }
    public AsyncRelayCommand PreviousTrackCommand { get; }
    public RelayCommand CommitSeekCommand { get; }
    public RelayCommand RefreshOutputDevicesCommand { get; }

    /// <summary>Chave "Original | Backing": parâmetro "Original" ou "Backing".</summary>
    public RelayCommand SelectAudioSourceCommand { get; }

    /// <summary>Ajuste fino do offset da backing; parâmetro em ms (ex.: "-100", "10").</summary>
    public RelayCommand NudgeBackingOffsetCommand { get; }

    /// <summary>Volta o offset da backing para zero.</summary>
    public RelayCommand ResetBackingOffsetCommand { get; }
    public RelayCommand ResetBackingVolumeCommand { get; }

    public PlayerViewModel(IAudioEngine audioEngine, IAlbumArtService? albumArtService = null, IBackingTrackService? backingService = null)
    {
        _audioEngine = audioEngine ?? throw new ArgumentNullException(nameof(audioEngine));
        _albumArtService = albumArtService;
        _backingService = backingService;
        _volumeLevel = (float)VolumeMath.GainToPosition(_audioEngine.Volume);

        PlayPauseCommand = new AsyncRelayCommand(PlayPauseAsync);
        StopCommand = new RelayCommand(Stop);
        NextTrackCommand = new AsyncRelayCommand(NextTrackAsync);
        PreviousTrackCommand = new AsyncRelayCommand(PreviousTrackAsync);
        CommitSeekCommand = new RelayCommand(p =>
        {
            if (p is long longVal)
            {
                CommitSeek(longVal);
            }
            else if (p is double doubleVal)
            {
                CommitSeek((long)Math.Round(doubleVal));
            }
        });
        RefreshOutputDevicesCommand = new RelayCommand(RefreshOutputDevices);
        SelectAudioSourceCommand = new RelayCommand(p =>
        {
            if (Enum.TryParse<AudioSourceMode>(p?.ToString(), ignoreCase: true, out var mode))
                IsBackingSelected = mode == AudioSourceMode.Backing;
        });
        NudgeBackingOffsetCommand = new RelayCommand(p =>
        {
            if (long.TryParse(p?.ToString(), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var delta))
                NudgeBackingOffset(delta);
        });
        ResetBackingOffsetCommand = new RelayCommand(() => BackingOffsetMs = 0);
        ResetBackingVolumeCommand = new RelayCommand(() => BackingVolume = 1f);

        _audioEngine.TrackEnded += OnAudioEngineTrackEnded;
        _audioEngine.PlaybackError += OnAudioEnginePlaybackError;

        // Não chamar RefreshOutputDevices() no construtor para evitar falhas durante testes unitários
        // O método será chamado explicitamente pela UI se necessário.
    }


    #region Backing track

    /// <summary>Backing track mixada na música atual (null = só a original).</summary>
    public BackingTrack? CurrentBacking
    {
        get => _currentBacking;
        private set
        {
            if (!SetProperty(ref _currentBacking, value)) return;
            OnPropertyChanged(nameof(HasBacking));
            OnPropertyChanged(nameof(IsBackingSelected));
            OnPropertyChanged(nameof(IsOriginalSelected));
            OnPropertyChanged(nameof(BackingOffsetMs));
            OnPropertyChanged(nameof(BackingOffsetDisplay));
            OnPropertyChanged(nameof(BackingFileName));
            OnPropertyChanged(nameof(BackingVolume));
            OnPropertyChanged(nameof(BackingVolumePercent));
        }
    }

    /// <summary>
    /// Como começam as músicas com backing em que o usuário ainda não escolheu Original/Backing
    /// (Configurações). Vale a partir da próxima música carregada.
    /// </summary>
    public AudioSourceMode DefaultBackingMode { get; set; } = AudioSourceMode.Backing;

    /// <summary>
    /// Escolha da setlist que está tocando (nula = segue <see cref="DefaultBackingMode"/>).
    /// Vale para todas as músicas dessa fila, inclusive em Próxima/Anterior.
    /// </summary>
    public AudioSourceMode? QueueBackingStartMode { get; set; }

    private string? _queuePresetMapName;

    /// <summary>
    /// Mapa de presets pedido pela setlist que está tocando (nulo = cada música usa o seu).
    /// Vale para todas as músicas dessa fila.
    /// </summary>
    public string? QueuePresetMapName
    {
        get => _queuePresetMapName;
        set => SetProperty(ref _queuePresetMapName, value);
    }

    /// <summary>Fim da barra de volume da backing (1,5 = 150%).</summary>
    public float BackingVolumeMaximum => BackingTrack.MaxVolume;

    /// <summary>
    /// Volume da backing (posição da barra, 0..1,5). De 0 a 100% usa a mesma curva perceptual do
    /// volume geral; de 100% a 150% é um reforço linear (150% = 1,5× a amplitude, cerca de +3,5 dB),
    /// para backings que vieram mais baixas que a mix original. Salvo na música.
    /// </summary>
    public float BackingVolume
    {
        get => CurrentBacking is null ? 1f : BackingGainToPosition(CurrentBacking.Volume);
        set
        {
            if (CurrentBacking is null) return;

            var gain = BackingPositionToGain(value);
            if (Math.Abs(gain - CurrentBacking.Volume) <= 0.0001f) return;

            _audioEngine.BackingVolume = gain;
            UpdateBacking(CurrentBacking.WithVolume(gain));
        }
    }

    public int BackingVolumePercent => (int)Math.Round(BackingVolume * 100);

    public static float BackingPositionToGain(float position)
    {
        if (float.IsNaN(position) || position <= 0f) return 0f;
        if (position <= 1f) return VolumeMath.PositionToGain(position);
        return Math.Min(position, BackingTrack.MaxVolume); // reforço: posição = ganho
    }

    public static float BackingGainToPosition(float gain) =>
        gain > 1f ? Math.Min(gain, BackingTrack.MaxVolume) : (float)VolumeMath.GainToPosition(gain);

    public bool HasBacking => CurrentBacking is not null;

    /// <summary>Nome do arquivo da backing (para a faixa da timeline).</summary>
    public string BackingFileName => CurrentBacking is null ? string.Empty : Path.GetFileName(CurrentBacking.FilePath);

    /// <summary>
    /// Chave "Original | Backing". Troca instantânea (só volume de cada canal) e a escolha
    /// fica salva na música.
    /// </summary>
    public bool IsBackingSelected
    {
        get => CurrentBacking?.PreferredMode == AudioSourceMode.Backing;
        set
        {
            if (CurrentBacking is null || IsBackingSelected == value) return;

            var mode = value ? AudioSourceMode.Backing : AudioSourceMode.Original;
            _audioEngine.ActiveSource = mode;
            UpdateBacking(CurrentBacking.WithPreferredMode(mode));
        }
    }

    public bool IsOriginalSelected => HasBacking && !IsBackingSelected;

    /// <summary>Toca original e backing juntas, para conferir o alinhamento (não é salvo).</summary>
    public bool ListenToBoth
    {
        get => _listenToBoth;
        set
        {
            if (!SetProperty(ref _listenToBoth, value)) return;
            _audioEngine.ListenToBoth = value;
        }
    }

    /// <summary>Offset da backing em ms: ela toca em (tempo da original + offset). Salvo na música.</summary>
    public long BackingOffsetMs
    {
        get => CurrentBacking?.OffsetMs ?? 0;
        set
        {
            if (CurrentBacking is null) return;

            var clamped = Math.Clamp(value, -BackingTrack.MaxAbsOffsetMs, BackingTrack.MaxAbsOffsetMs);
            if (clamped == CurrentBacking.OffsetMs) return;

            _audioEngine.BackingOffsetMs = clamped;
            UpdateBacking(CurrentBacking.WithOffset(clamped));
        }
    }

    /// <summary>Offset formatado com sinal, ex.: "+1,250 s" / "−0,080 s".</summary>
    public string BackingOffsetDisplay => FormatOffset(BackingOffsetMs);

    public void NudgeBackingOffset(long deltaMs) => BackingOffsetMs += deltaMs;

    /// <summary>
    /// Depois de vincular, trocar ou remover a backing de uma música: se ela é a que está
    /// tocando, aplica a mudança na hora (mantendo a posição e o play).
    /// </summary>
    public async Task ReloadBackingAsync(Guid trackId)
    {
        if (CurrentTrack is null || CurrentTrack.Id != trackId)
            return;

        var problem = await AttachBackingForAsync(CurrentTrack);
        if (problem is not null)
            StatusMessage = problem;
    }

    public static string FormatOffset(long offsetMs)
    {
        var sign = offsetMs > 0 ? "+" : offsetMs < 0 ? "−" : "";
        var seconds = Math.Abs(offsetMs) / 1000.0;
        return sign + seconds.ToString("0.000", Loc.Culture) + " s";
    }

    /// <summary>
    /// Procura a backing da música e a coloca no motor. Sem backing (ou com erro), toca só a original.
    /// Devolve uma mensagem quando a backing existe mas não pôde ser usada.
    /// </summary>
    private async Task<string?> AttachBackingForAsync(Track track)
    {
        ListenToBoth = false;
        if (_backingService is null)
            return null;

        BackingTrack? backing;
        try
        {
            backing = await _backingService.GetForTrackAsync(track.Id);
        }
        catch (Exception)
        {
            backing = null; // banco indisponível: segue com a original
        }

        if (backing is null)
        {
            if (_audioEngine.HasBacking) _audioEngine.DetachBacking();
            CurrentBacking = null;
            return null;
        }

        try
        {
            // Sem escolha própria na música, começa no modo das Configurações.
            // Prioridade: escolha da música > escolha da setlist > Configurações.
            var playback = backing.ForPlayback(QueueBackingStartMode ?? DefaultBackingMode);
            await _audioEngine.AttachBackingAsync(playback);
            CurrentBacking = playback;
            return null;
        }
        catch (Exception ex)
        {
            if (_audioEngine.HasBacking) _audioEngine.DetachBacking();
            CurrentBacking = null;
            return Loc.T("Player_BackingUnavailable", ex.Message);
        }
    }

    private void UpdateBacking(BackingTrack updated)
    {
        CurrentBacking = updated;
        _ = PersistBackingAsync();
    }

    /// <summary>
    /// Salva a versão mais recente, uma gravação por vez. Enquanto uma gravação espera a vez,
    /// novos pedidos não criam outra (arrastar a barra de volume não gera dezenas de gravações):
    /// a que está esperando já vai gravar o valor mais novo.
    /// </summary>
    private async Task PersistBackingAsync()
    {
        if (_backingService is null || _backingSavePending) return;

        _backingSavePending = true;
        await _backingSaveGate.WaitAsync();
        _backingSavePending = false;
        try
        {
            if (CurrentBacking is { } latest)
                await _backingService.SaveAsync(latest);
        }
        catch (Exception ex)
        {
            StatusMessage = Loc.T("Player_BackingSaveFailed", ex.Message);
        }
        finally
        {
            _backingSaveGate.Release();
        }
    }

    #endregion

    public void RefreshOutputDevices()
    {
        OutputDevices.Clear();
        var devices = _audioEngine.GetOutputDevices();
        if (devices == null)
            return;

        foreach (var device in devices)
        {
            OutputDevices.Add(device);
        }

        var match = OutputDevices.FirstOrDefault(d => d.DeviceId == _audioEngine.SelectedDeviceId)
                    ?? OutputDevices.FirstOrDefault(d => d.IsDefault)
                    ?? OutputDevices.FirstOrDefault();


        _selectedOutputDevice = match;
        OnPropertyChanged(nameof(SelectedOutputDevice));
    }

    /// <param name="backingStartMode">
    /// Só quando <paramref name="contextQueue"/> é uma nova fila: como começam as backings dela
    /// (escolha da setlist). Nulo = segue as Configurações.
    /// </param>
    /// <param name="presetMapName">Só com uma nova fila: o mapa de presets pedido pela setlist (opcional).</param>
    public Task PlayTrackAsync(Track track, IEnumerable<Track>? contextQueue = null, AudioSourceMode? backingStartMode = null, string? presetMapName = null) =>
        PlayTrackCoreAsync(track, contextQueue, backingStartMode, presetMapName, CountInTrigger.Start);

    private async Task PlayTrackCoreAsync(Track track, IEnumerable<Track>? contextQueue, AudioSourceMode? backingStartMode, string? presetMapName, CountInTrigger trigger)
    {
        ArgumentNullException.ThrowIfNull(track);

        if (track.IsOffline)
        {
            StatusMessage = Loc.T("Player_Offline", track.Title);
            return;
        }

        if (contextQueue is not null)
        {
            // Próxima/Anterior passam a própria fila: a escolha da setlist continua valendo.
            if (!ReferenceEquals(contextQueue, _queue))
            {
                var newQueue = contextQueue.ToList();
                _queue.Clear();
                _queue.AddRange(newQueue);
                QueueBackingStartMode = backingStartMode;
                QueuePresetMapName = presetMapName;
            }
        }
        else if (_queue.Count == 0 || !_queue.Any(t => t.Id == track.Id))
        {
            _queue.Clear();
            _queue.Add(track);
            QueueBackingStartMode = null;
            QueuePresetMapName = null;
        }

        _currentQueueIndex = _queue.FindIndex(t => t.Id == track.Id);

        try
        {
            await _audioEngine.LoadAsync(track);
            CurrentTrack = track;
            TotalDurationMs = _audioEngine.TotalDurationMs;
            CurrentPositionMs = 0;

            // A backing entra antes do Play: começa a tocar já mixada, sem recriar a saída.
            var backingProblem = await AttachBackingForAsync(track);

            StartPlayback(track, trigger);
            IsPlaying = _audioEngine.State == PlaybackState.Playing;
            StatusMessage = backingProblem ?? (_audioEngine.IsCountingIn
                ? Loc.T("Player_CountIn", track.Title, FormatBpm(track.Bpm!.Value))
                : Loc.T("Player_PlayingWithArtist", track.Title, track.Artist));
        }
        catch (Exception ex)
        {
            IsPlaying = false;
            CurrentBacking = null;
            StatusMessage = Loc.T("Player_PlayFailed", track.Title, ex.Message);
        }
    }

    public async Task PlayPauseAsync()
    {
        if (CurrentTrack is null)
        {
            var firstOnlineIndex = _queue.FindIndex(t => !t.IsOffline);
            if (firstOnlineIndex >= 0)
            {
                await PlayTrackAsync(_queue[firstOnlineIndex], _queue);
            }
            return;
        }

        if (IsPlaying)
        {
            _audioEngine.Pause();
            IsPlaying = false;
            StatusMessage = Loc.T("Player_Paused");
        }
        else
        {
            // Retomar do meio conta como "retomar"; uma música parada no 00:00 conta como início.
            var trigger = _audioEngine.CurrentPositionMs > 0 ? CountInTrigger.Resume : CountInTrigger.Start;
            StartPlayback(CurrentTrack, trigger);
            IsPlaying = _audioEngine.State == PlaybackState.Playing;
            StatusMessage = _audioEngine.IsCountingIn
                ? Loc.T("Player_CountIn", CurrentTrack.Title, FormatBpm(CurrentTrack.Bpm!.Value))
                : Loc.T("Player_Playing", CurrentTrack.Title);
        }
    }

    public void Stop()
    {
        _audioEngine.Stop();
        IsPlaying = false;
        CurrentPositionMs = 0;
        StatusMessage = Loc.T("Player_Stopped");
    }

    public Task NextTrackAsync() => AdvanceAsync(CountInTrigger.Start);

    /// <summary>Próxima música da fila: pelo botão/atalho (início) ou porque a anterior terminou.</summary>
    private async Task AdvanceAsync(CountInTrigger trigger)
    {
        var nextIndex = FindNextOnlineIndex(_currentQueueIndex);
        if (nextIndex >= 0)
        {
            await PlayTrackCoreAsync(_queue[nextIndex], _queue, null, null, trigger);
        }
        else
        {
            Stop();
            StatusMessage = Loc.T("Player_QueueEnd");
        }
    }

    public async Task PreviousTrackAsync()
    {
        if (CurrentTrack is null)
            return;

        if (CurrentPositionMs > PreviousTrackThresholdMs)
        {
            BeginSeek();
            CommitSeek(0);
            StatusMessage = Loc.T("Player_Restarting", CurrentTrack.Title);
            return;
        }

        var prevIndex = FindPreviousOnlineIndex(_currentQueueIndex);
        if (prevIndex >= 0)
        {
            await PlayTrackAsync(_queue[prevIndex], _queue);
        }
        else
        {
            BeginSeek();
            CommitSeek(0);
        }
    }

    public void BeginSeek()
    {
        if (_isSeeking) return;
        _isSeeking = true;
        // Pausar áudio durante seek para evitar disparo de MIDI intermediário
        _wasPlayingBeforeSeek = _audioEngine.State == PlaybackState.Playing;
        if (_wasPlayingBeforeSeek)
        {
            _audioEngine.Pause();
        }
    }

    public void Scrub(long positionMs)
    {
        _isSeeking = true;
        var clamped = Math.Clamp(positionMs, 0, Math.Max(0, TotalDurationMs));
        CurrentPositionMs = clamped;
    }

    public void CommitSeek(long positionMs)
    {
        if (!_isSeeking) return;
        _isSeeking = false;
        var clamped = Math.Clamp(positionMs, 0, Math.Max(0, TotalDurationMs));
        _audioEngine.Seek(clamped);
        CurrentPositionMs = clamped;
        // Retomar reprodução se estava tocando antes do seek
        if (_wasPlayingBeforeSeek)
        {
            _audioEngine.Play();
            _wasPlayingBeforeSeek = false;
        }
    }

    /// <summary>
    /// Método de polling invocado periodicamente pela interface gráfica.
    /// Apenas lê o Master Clock (IAudioEngine.CurrentPositionMs) sem introduzir deriva de relógio.
    /// </summary>
    /// <summary>Descrição da saída de áudio (bit-perfect/compartilhado), atualizada pelo timer da UI.</summary>
    public string? OutputDescription
    {
        get => _outputDescription;
        private set
        {
            if (SetProperty(ref _outputDescription, value))
                OnPropertyChanged(nameof(IsBitPerfect));
        }
    }

    public bool IsBitPerfect => _outputDescription?.StartsWith("Bit-perfect", StringComparison.Ordinal) == true;

    public void UpdateProgress()
    {
        OutputDescription = _audioEngine.OutputDescription;

        if (_isSeeking)
            return;

        var enginePos = _audioEngine.CurrentPositionMs;
        if (enginePos != CurrentPositionMs)
        {
            CurrentPositionMs = enginePos;
        }

        var engineTotal = _audioEngine.TotalDurationMs;
        if (engineTotal != TotalDurationMs)
        {
            TotalDurationMs = engineTotal;
        }

        var enginePlaying = _audioEngine.State == PlaybackState.Playing;
        if (enginePlaying != IsPlaying)
        {
            IsPlaying = enginePlaying;
        }
    }

    private int FindNextOnlineIndex(int startIndex)
    {
        for (var i = startIndex + 1; i < _queue.Count; i++)
        {
            if (!_queue[i].IsOffline)
                return i;
        }

        return -1;
    }

    private int FindPreviousOnlineIndex(int startIndex)
    {
        for (var i = startIndex - 1; i >= 0; i--)
        {
            if (!_queue[i].IsOffline)
                return i;
        }

        return -1;
    }

    private void OnAudioEngineTrackEnded(object? sender, EventArgs e)
    {
        _ = AdvanceAsync(CountInTrigger.AutoAdvance);
    }

    /// <summary>BPM no idioma atual, sem ",0" quando é inteiro (ex.: "120", "128,5").</summary>
    public static string FormatBpm(double bpm) => bpm.ToString("0.#", Loc.Culture);

    private void OnAudioEnginePlaybackError(object? sender, string errorMessage)
    {
        IsPlaying = false;
        StatusMessage = Loc.T("Player_AudioError", errorMessage);
    }

    private static string FormatTime(long milliseconds)
    {
        var ts = TimeSpan.FromMilliseconds(Math.Max(0, milliseconds));
        return $"{(int)ts.TotalMinutes:00}:{ts.Seconds:00}";
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _audioEngine.TrackEnded -= OnAudioEngineTrackEnded;
        _audioEngine.PlaybackError -= OnAudioEnginePlaybackError;
        _disposed = true;
    }
}
