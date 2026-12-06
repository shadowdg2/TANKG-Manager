using System.Collections.ObjectModel;
using TANKGManager.Core.Models;
using TANKGManager.Core.Services;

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
    private string _statusMessage = "Pronto para reprodução.";
    private bool _isSeeking;
    private bool _wasPlayingBeforeSeek;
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
            }
        }
    }

    public string Title => CurrentTrack?.Title ?? "Nenhuma música selecionada";
    public string Artist => CurrentTrack?.Artist ?? "-";
    public string Album => CurrentTrack?.Album ?? "-";
    public bool HasTrack => CurrentTrack is not null;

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

    public float Volume
    {
        get => _audioEngine.Volume;
        set
        {
            var clamped = Math.Clamp(value, 0.0f, 1.0f);
            if (Math.Abs(_audioEngine.Volume - clamped) > 0.001f)
            {
                _audioEngine.Volume = clamped;
                OnPropertyChanged();
                OnPropertyChanged(nameof(VolumePercent));
            }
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

    public PlayerViewModel(IAudioEngine audioEngine)
    {
        _audioEngine = audioEngine ?? throw new ArgumentNullException(nameof(audioEngine));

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
            StatusMessage = $"Mídia offline: '{track.Title}' não pode ser reproduzida.";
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
            StatusMessage = $"Reproduzindo: {track.Title} - {track.Artist}";
        }
        catch (Exception ex)
        {
            IsPlaying = false;
            StatusMessage = $"Falha ao reproduzir '{track.Title}': {ex.Message}";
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
            StatusMessage = "Reprodução pausada.";
        }
        else
        {
            _audioEngine.Play();
            IsPlaying = _audioEngine.State == PlaybackState.Playing;
            StatusMessage = $"Reproduzindo: {CurrentTrack.Title}";
        }
    }

    public void Stop()
    {
        _audioEngine.Stop();
        IsPlaying = false;
        CurrentPositionMs = 0;
        StatusMessage = "Reprodução parada.";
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
            StatusMessage = "Fim da fila de reprodução.";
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
            StatusMessage = $"Reiniciando '{CurrentTrack.Title}'.";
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
    public void UpdateProgress()
    {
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
        StatusMessage = $"Erro de áudio: {errorMessage}";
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
