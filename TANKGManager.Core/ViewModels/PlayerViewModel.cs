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
                OnPropertyChanged(nameof(HasTrack));
                _ = LoadAlbumArtAsync(value);
            }
        }
    }

    public string Title => CurrentTrack?.Title ?? Loc.T("Player_NoTrack");
    public string Artist => CurrentTrack?.Artist ?? "-";
    public string Album => CurrentTrack?.Album ?? "-";
    public bool HasTrack => CurrentTrack is not null;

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

    public PlayerViewModel(IAudioEngine audioEngine, IAlbumArtService? albumArtService = null)
    {
        _audioEngine = audioEngine ?? throw new ArgumentNullException(nameof(audioEngine));
        _albumArtService = albumArtService;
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

        _audioEngine.TrackEnded += OnAudioEngineTrackEnded;
        _audioEngine.PlaybackError += OnAudioEnginePlaybackError;

        // Não chamar RefreshOutputDevices() no construtor para evitar falhas durante testes unitários
        // O método será chamado explicitamente pela UI se necessário.
    }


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

    public async Task PlayTrackAsync(Track track, IEnumerable<Track>? contextQueue = null)
    {
        ArgumentNullException.ThrowIfNull(track);

        if (track.IsOffline)
        {
            StatusMessage = Loc.T("Player_Offline", track.Title);
            return;
        }

        if (contextQueue is not null)
        {
            _queue.Clear();
            _queue.AddRange(contextQueue);
        }
        else if (_queue.Count == 0 || !_queue.Any(t => t.Id == track.Id))
        {
            _queue.Clear();
            _queue.Add(track);
        }

        _currentQueueIndex = _queue.FindIndex(t => t.Id == track.Id);

        try
        {
            await _audioEngine.LoadAsync(track);
            CurrentTrack = track;
            TotalDurationMs = _audioEngine.TotalDurationMs;
            CurrentPositionMs = 0;

            _audioEngine.Play();
            IsPlaying = _audioEngine.State == PlaybackState.Playing;
            StatusMessage = Loc.T("Player_PlayingWithArtist", track.Title, track.Artist);
        }
        catch (Exception ex)
        {
            IsPlaying = false;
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
            _audioEngine.Play();
            IsPlaying = _audioEngine.State == PlaybackState.Playing;
            StatusMessage = Loc.T("Player_Playing", CurrentTrack.Title);
        }
    }

    public void Stop()
    {
        _audioEngine.Stop();
        IsPlaying = false;
        CurrentPositionMs = 0;
        StatusMessage = Loc.T("Player_Stopped");
    }

    public async Task NextTrackAsync()
    {
        var nextIndex = FindNextOnlineIndex(_currentQueueIndex);
        if (nextIndex >= 0)
        {
            await PlayTrackAsync(_queue[nextIndex], _queue);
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
        _ = NextTrackAsync();
    }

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
