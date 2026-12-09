using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using TANKGManager.Core.Exceptions;
using TANKGManager.Core.Models;
using TANKGManager.Core.Services;
using CorePlaybackState = TANKGManager.Core.Models.PlaybackState;
using TANKGManager.Core.Localization;
using TANKGManager.Core.Utils;

namespace TANKGManager.Infrastructure.Audio;

/// <summary>
/// Motor de reprodução de áudio baseado em NAudio com WASAPI (compartilhado ou exclusivo/bit-perfect).
/// Atua como Master Clock expondo a posição real do stream de áudio em milissegundos.
///
/// Com backing track: original e backing são mixados aqui mesmo (MixingSampleProvider), no mesmo
/// relógio. O relógio continua sendo a música original; a backing segue com o offset.
/// </summary>
[SupportedOSPlatform("windows")]
#pragma warning disable CS0618 // WasapiOut solicitado explicitamente nesta etapa
public sealed class NAudioEngine : IAudioEngine
{
    private const int WasapiLatencyMs = 100;

    private readonly object _syncLock = new();
    private AudioFileReader? _audioFileReader;
    private WasapiOut? _wasapiOut;
    private float _volume = 1.0f;
    private bool _suppressPlaybackStopped;
    private bool _disposed;
    private bool _exclusiveMode;
    private int _sourceBitsPerSample;
    private string? _outputDescription;

    // Contagem antes do play (8B): fica entre a música e a saída, nos três modos.
    private CountInSampleProvider? _countIn;
    private const float CountInClickLevel = 0.6f;

    // Backing track (modo "Mixado")
    private readonly object _mixLock = new(); // torna atômicos: leitura do mixer × seek/offset
    private AlignedBackingProvider? _backing;
    private MixingSampleProvider? _mixer;
    private AudioSourceMode _activeSource = AudioSourceMode.Backing;
    private bool _listenToBoth;
    private float _backingVolume = BackingTrack.DefaultVolume;
    private long _backingOffsetMs;

    public CorePlaybackState State { get; private set; } = CorePlaybackState.Stopped;
    public Guid? CurrentTrackId { get; private set; }
    public string? SelectedDeviceId { get; private set; }

    public string? OutputDescription
    {
        get { lock (_syncLock) return _outputDescription; }
    }

    public bool ExclusiveMode
    {
        get => _exclusiveMode;
        set
        {
            bool wasPlaying;
            lock (_syncLock)
            {
                if (_exclusiveMode == value) return;
                _exclusiveMode = value;
                if (_audioFileReader is null) return;

                // Recria a saída no novo modo, mantendo a posição.
                wasPlaying = State == CorePlaybackState.Playing;
                ReleaseOutputLocked();
                State = CorePlaybackState.Paused;
            }

            if (wasPlaying) Play();
        }
    }

    public long CurrentPositionMs
    {
        get
        {
            lock (_syncLock)
            {
                if (_audioFileReader is null)
                    return 0;

                var ms = (long)Math.Round(_audioFileReader.CurrentTime.TotalMilliseconds);
                return Math.Clamp(ms, 0, TotalDurationMs);
            }
        }
    }

    public long TotalDurationMs
    {
        get
        {
            lock (_syncLock)
            {
                if (_audioFileReader is null)
                    return 0;

                return Math.Max(0L, (long)Math.Round(_audioFileReader.TotalTime.TotalMilliseconds));
            }
        }
    }

    public float Volume
    {
        get => _volume;
        set
        {
            if (float.IsNaN(value) || value < 0.0f || value > 1.0f)
                throw new ArgumentOutOfRangeException(nameof(value), "O volume deve estar entre 0.0 e 1.0.");

            lock (_syncLock)
            {
                _volume = value;
                ApplyGainsLocked();
            }
        }
    }

    public bool HasBacking
    {
        get { lock (_syncLock) return _backing is not null; }
    }

    public AudioSourceMode ActiveSource
    {
        get { lock (_syncLock) return _activeSource; }
        set
        {
            if (!Enum.IsDefined(value))
                throw new ArgumentOutOfRangeException(nameof(value));

            lock (_syncLock)
            {
                _activeSource = value;
                ApplyGainsLocked();
            }
        }
    }

    public bool ListenToBoth
    {
        get { lock (_syncLock) return _listenToBoth; }
        set
        {
            lock (_syncLock)
            {
                _listenToBoth = value;
                ApplyGainsLocked();
            }
        }
    }

    public long BackingOffsetMs
    {
        get { lock (_syncLock) return _backingOffsetMs; }
        set
        {
            if (value is < -BackingTrack.MaxAbsOffsetMs or > BackingTrack.MaxAbsOffsetMs)
                throw new ArgumentOutOfRangeException(nameof(value));

            lock (_syncLock)
            {
                _backingOffsetMs = value;
                if (_backing is null) return;
                lock (_mixLock) _backing.OffsetMs = value;
            }
        }
    }

    public float BackingVolume
    {
        get { lock (_syncLock) return _backingVolume; }
        set
        {
            if (float.IsNaN(value) || value < BackingTrack.MinVolume || value > BackingTrack.MaxVolume)
                throw new ArgumentOutOfRangeException(nameof(value), "O volume da backing deve estar entre 0 e 1,5.");

            lock (_syncLock)
            {
                _backingVolume = value;
                ApplyGainsLocked();
            }
        }
    }

    public event EventHandler? TrackEnded;
    public event EventHandler<string>? PlaybackError;

    public IReadOnlyList<AudioOutputDevice> GetOutputDevices()
    {
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            string? defaultDeviceId = null;
            try
            {
                using var defaultDevice = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
                defaultDeviceId = defaultDevice.ID;
            }
            catch (COMException)
            {
                // Sem dispositivo padrão ativo no sistema
            }

            var devices = new List<AudioOutputDevice>();
            foreach (var device in enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
            {
                using (device)
                {
                    devices.Add(new AudioOutputDevice(
                        device.ID,
                        device.FriendlyName,
                        string.Equals(device.ID, defaultDeviceId, StringComparison.OrdinalIgnoreCase)));
                }
            }

            return devices;
        }
        catch (COMException)
        {
            return [];
        }
    }

    public void SelectOutputDevice(string? deviceId)
    {
        bool wasPlaying;
        lock (_syncLock)
        {
            SelectedDeviceId = string.IsNullOrWhiteSpace(deviceId) ? null : deviceId;
            if (_audioFileReader is null)
                return;

            wasPlaying = State == CorePlaybackState.Playing;
            ReleaseOutputLocked();
            State = CorePlaybackState.Paused;
        }

        if (wasPlaying)
        {
            Play();
        }
    }

    public Task LoadAsync(Track track)
    {
        ArgumentNullException.ThrowIfNull(track);
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (track.IsOffline)
            throw new AudioFileAccessException(Loc.T("Audio_Offline", track.Title));

        if (!File.Exists(track.FilePath))
            throw new AudioFileAccessException(Loc.T("Audio_FileNotFound", track.FilePath));

        if (!SupportedAudioFormats.IsSupported(track.FilePath))
            throw new UnsupportedAudioFormatException(Loc.T("Audio_Unsupported", track.FilePath));

        lock (_syncLock)
        {
            ReleaseAllMediaLocked();

            try
            {
                var reader = new AudioFileReader(track.FilePath)
                {
                    Volume = _volume
                };
                _audioFileReader = reader;
                _sourceBitsPerSample = AudioFormatProbe.GetSourceBitsPerSample(track.FilePath);
                CurrentTrackId = track.Id;
                State = CorePlaybackState.Stopped;
            }
            catch (Exception ex) when (ex is not AudioFileAccessException and not UnsupportedAudioFormatException)
            {
                ReleaseAllMediaLocked();
                throw new AudioFileAccessException(Loc.T("Audio_OpenFailed", track.FilePath), ex);
            }
        }

        return Task.CompletedTask;
    }

    public Task AttachBackingAsync(BackingTrack backing)
    {
        ArgumentNullException.ThrowIfNull(backing);
        ObjectDisposedException.ThrowIf(_disposed, this);

        lock (_syncLock)
        {
            if (_audioFileReader is null || CurrentTrackId != backing.TrackId)
                throw new InvalidOperationException("Carregue a música da backing track antes de vinculá-la ao player.");
        }

        if (backing.IsOffline || !File.Exists(backing.FilePath))
            throw new AudioFileAccessException(Loc.T("Audio_FileNotFound", backing.FilePath));

        if (SupportedAudioFormats.RequiresConversion(backing.FilePath))
            throw new UnsupportedAudioFormatException(Loc.T("Err_BackingNeedsConversion", Path.GetExtension(backing.FilePath)));

        if (!SupportedAudioFormats.IsSupportedForBacking(backing.FilePath))
            throw new UnsupportedAudioFormatException(Loc.T("Audio_Unsupported", backing.FilePath));

        // Abre o arquivo fora do lock (pode demorar um pouco em .m4a).
        AudioFileReader reader;
        try
        {
            reader = new AudioFileReader(backing.FilePath);
        }
        catch (Exception ex)
        {
            throw new AudioFileAccessException(Loc.T("Audio_OpenFailed", backing.FilePath), ex);
        }

        bool wasPlaying;
        lock (_syncLock)
        {
            if (_audioFileReader is null || CurrentTrackId != backing.TrackId)
            {
                // A música mudou enquanto o arquivo abria.
                reader.Dispose();
                throw new InvalidOperationException("A música carregada mudou antes de a backing track ser aberta.");
            }

            AlignedBackingProvider provider;
            try
            {
                var timelineFrames = _audioFileReader.Length / _audioFileReader.WaveFormat.BlockAlign;
                provider = new AlignedBackingProvider(reader, _audioFileReader.WaveFormat, timelineFrames, backing.OffsetMs);
            }
            catch
            {
                reader.Dispose();
                throw;
            }

            // A cadeia de saída muda (mixer), então a saída é recriada mantendo a posição.
            wasPlaying = State == CorePlaybackState.Playing;
            ReleaseOutputLocked();
            DisposeBackingLocked();

            _backing = provider;
            _backingOffsetMs = backing.OffsetMs;
            _backingVolume = backing.Volume;
            _activeSource = backing.PreferredMode;
            _backing.SeekTimeline(CurrentTimelineFrameLocked());
            ApplyGainsLocked();

            if (State == CorePlaybackState.Playing)
                State = CorePlaybackState.Paused;
        }

        if (wasPlaying) Play();
        return Task.CompletedTask;
    }

    public void DetachBacking()
    {
        bool wasPlaying;
        lock (_syncLock)
        {
            if (_backing is null)
                return;

            wasPlaying = State == CorePlaybackState.Playing;
            ReleaseOutputLocked();
            DisposeBackingLocked();
            ApplyGainsLocked();

            if (State == CorePlaybackState.Playing)
                State = CorePlaybackState.Paused;
        }

        if (wasPlaying) Play();
    }

    public bool IsCountingIn
    {
        get { lock (_syncLock) return State == CorePlaybackState.Playing && _countIn?.IsActive == true; }
    }

    public void Play() => PlayCore(countIn: null);

    public void PlayWithCountIn(double bpm, int beats)
    {
        if (!double.IsFinite(bpm) || bpm <= 0) throw new ArgumentOutOfRangeException(nameof(bpm));
        if (beats <= 0) throw new ArgumentOutOfRangeException(nameof(beats));
        PlayCore((bpm, beats));
    }

    private void PlayCore((double Bpm, int Beats)? countIn)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        string? errorMessage = null;
        lock (_syncLock)
        {
            if (_audioFileReader is null)
                return;

            if (State == CorePlaybackState.Playing)
                return;

            try
            {
                if (_wasapiOut is null)
                {
                    InitializeWasapiOutputLocked();
                }

                EnsureMixerInputsLocked();

                if (countIn is { } c) _countIn?.Arm(c.Bpm, c.Beats, _volume * CountInClickLevel);
                else _countIn?.Cancel();

                _wasapiOut!.Play();
                State = CorePlaybackState.Playing;
            }
            catch (Exception ex)
            {
                ReleaseOutputLocked();
                State = CorePlaybackState.Stopped;
                errorMessage = Loc.T("Audio_StartFailed", ex.Message);
            }
        }

        if (errorMessage is not null)
        {
            PlaybackError?.Invoke(this, errorMessage);
        }
    }

    public void Pause()
    {
        lock (_syncLock)
        {
            if (_wasapiOut is null || State != CorePlaybackState.Playing)
                return;

            _countIn?.Cancel(); // pausar no meio da contagem descarta os cliques restantes
            _wasapiOut.Pause();
            State = CorePlaybackState.Paused;
        }
    }

    public void Stop()
    {
        lock (_syncLock)
        {
            if (_audioFileReader is null)
                return;

            ReleaseOutputLocked();
            lock (_mixLock)
            {
                _audioFileReader.Position = 0;
                _backing?.SeekTimeline(0);
            }
            State = CorePlaybackState.Stopped;
        }
    }

    public void Seek(long positionMs)
    {
        lock (_syncLock)
        {
            if (_audioFileReader is null)
                return;

            var clampedMs = Math.Clamp(positionMs, 0L, TotalDurationMs);
            _countIn?.Cancel();

            // Original e backing se movem juntas, sem o mixer ler no meio do caminho.
            lock (_mixLock)
            {
                _audioFileReader.CurrentTime = TimeSpan.FromMilliseconds(clampedMs);
                _backing?.SeekTimeline(CurrentTimelineFrameLocked());
            }

            EnsureMixerInputsLocked();
        }
    }

    private void InitializeWasapiOutputLocked()
    {
        if (_audioFileReader is null)
            return;

        using var enumerator = new MMDeviceEnumerator();
        MMDevice? device = null;

        if (!string.IsNullOrWhiteSpace(SelectedDeviceId))
        {
            try
            {
                device = enumerator.GetDevice(SelectedDeviceId);
                if (device.State != DeviceState.Active)
                {
                    device.Dispose();
                    device = null;
                }
            }
            catch (COMException)
            {
                device = null;
            }
        }

        device ??= enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);

        WasapiOut? wasapiOut = null;
        string description;

        if (_backing is not null)
        {
            // Mixado: a soma recalcula o áudio, então não há bit-perfect; usa o modo compartilhado.
            _mixer = new MixingSampleProvider(_audioFileReader.WaveFormat) { ReadFully = false };
            EnsureMixerInputsLocked();
            wasapiOut = new WasapiOut(device, AudioClientShareMode.Shared, useEventSync: false, latency: WasapiLatencyMs);
            wasapiOut.Init(new SampleToWaveProvider(WithCountIn(new LockedSampleProvider(_mixer, _mixLock))));
            var khz = (_audioFileReader.WaveFormat.SampleRate / 1000.0).ToString("0.###", Loc.Culture);
            description = Loc.T("Output_Mixed", khz);
        }
        else if (_exclusiveMode)
        {
            // Bit-perfect: formato exato do arquivo (mesma taxa e canais), sem o mixer do Windows.
            // Sem contagem armada, o CountInSampleProvider só repassa as amostras: segue bit-perfect.
            var plan = ExclusiveFormatPlanner.Choose(WithCountIn(_audioFileReader), _sourceBitsPerSample,
                format => device.AudioClient.IsFormatSupported(AudioClientShareMode.Exclusive, format));

            if (plan is not null)
            {
                try
                {
                    wasapiOut = new WasapiOut(device, AudioClientShareMode.Exclusive, useEventSync: true, latency: WasapiLatencyMs);
                    wasapiOut.Init(plan.Provider);
                    description = plan.Description;
                }
                catch (Exception ex)
                {
                    wasapiOut?.Dispose();
                    wasapiOut = null;
                    description = Loc.T("Output_SharedExclusiveUnavailable", ex.Message);
                }
            }
            else
            {
                description = Loc.T("Output_SharedFormatRejected");
            }

            if (wasapiOut is null)
            {
                // Dispositivo ocupado por outro app em modo exclusivo, ou formato não suportado:
                // toca mesmo assim no modo compartilhado e avisa na interface.
                device = enumerator.GetDevice(device.ID);
            }
        }
        else
        {
            description = Loc.T("Output_Shared");
        }

        if (wasapiOut is null)
        {
            wasapiOut = new WasapiOut(device, AudioClientShareMode.Shared, useEventSync: false, latency: WasapiLatencyMs);
            wasapiOut.Init(new SampleToWaveProvider(WithCountIn(_audioFileReader)));
        }

        wasapiOut.PlaybackStopped += OnWasapiPlaybackStopped;
        _wasapiOut = wasapiOut;
        _outputDescription = description;
    }

    private void OnWasapiPlaybackStopped(object? sender, StoppedEventArgs e)
    {
        var raiseEnded = false;
        string? error = null;

        lock (_syncLock)
        {
            if (_suppressPlaybackStopped)
                return;

            if (e.Exception is not null)
            {
                ReleaseOutputLocked();
                State = CorePlaybackState.Stopped;
                error = Loc.T("Audio_DeviceInterrupted", e.Exception.Message);
            }
            else if (_audioFileReader is not null && _audioFileReader.Position >= _audioFileReader.Length)
            {
                State = CorePlaybackState.Stopped;
                raiseEnded = true;
            }
        }

        if (error is not null)
        {
            PlaybackError?.Invoke(this, error);
        }
        else if (raiseEnded)
        {
            TrackEnded?.Invoke(this, EventArgs.Empty);
        }
    }

    private void ReleaseOutputLocked()
    {
        if (_wasapiOut is null)
            return;

        _suppressPlaybackStopped = true;
        try
        {
            _wasapiOut.PlaybackStopped -= OnWasapiPlaybackStopped;
            _wasapiOut.Stop();
            _wasapiOut.Dispose();
        }
        catch (Exception)
        {
            // Ignora falhas ao liberar dispositivo já desconectado
        }
        finally
        {
            _wasapiOut = null;
            _mixer = null;
            _countIn = null;
            _outputDescription = null;
            _suppressPlaybackStopped = false;
        }
    }

    private void ReleaseAllMediaLocked()
    {
        ReleaseOutputLocked();
        DisposeBackingLocked();
        _listenToBoth = false;

        if (_audioFileReader is not null)
        {
            _audioFileReader.Dispose();
            _audioFileReader = null;
        }

        CurrentTrackId = null;
        State = CorePlaybackState.Stopped;
    }

    /// <summary>Coloca a contagem (desarmada) na frente do áudio que vai para a saída.</summary>
    private CountInSampleProvider WithCountIn(ISampleProvider source) => _countIn = new CountInSampleProvider(source);

    /// <summary>Posição da original em quadros (o relógio da linha do tempo).</summary>
    private long CurrentTimelineFrameLocked() =>
        _audioFileReader is null ? 0 : _audioFileReader.Position / _audioFileReader.WaveFormat.BlockAlign;

    /// <summary>Aplica volume geral + chave Original/Backing aos dois canais.</summary>
    private void ApplyGainsLocked()
    {
        if (_audioFileReader is null)
            return;

        if (_backing is null)
        {
            _audioFileReader.Volume = _volume;
            return;
        }

        var (original, backing) = BackingMath.ChannelGains(_volume, _backingVolume, _activeSource, _listenToBoth);
        _audioFileReader.Volume = original;
        _backing.Volume = backing;
    }

    /// <summary>
    /// O mixer descarta um canal quando ele termina (fim da música). Antes de tocar de novo
    /// (ou depois de um seek), recoloca os dois canais.
    /// </summary>
    private void EnsureMixerInputsLocked()
    {
        if (_mixer is null || _audioFileReader is null || _backing is null)
            return;

        lock (_mixLock)
        {
            if (_mixer.MixerInputs.Count() == 2)
                return;

            _mixer.RemoveAllMixerInputs();
            _mixer.AddMixerInput((ISampleProvider)_audioFileReader);
            _mixer.AddMixerInput(_backing);
        }
    }

    private void DisposeBackingLocked()
    {
        if (_backing is null)
            return;

        _mixer = null;
        _backing.Dispose();
        _backing = null;
    }

    /// <summary>Lê o mixer segurando o mesmo lock usado no seek: original e backing nunca se desalinham.</summary>
    private sealed class LockedSampleProvider(ISampleProvider inner, object gate) : ISampleProvider
    {
        public WaveFormat WaveFormat => inner.WaveFormat;

        public int Read(Span<float> buffer)
        {
            lock (gate) return inner.Read(buffer);
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        lock (_syncLock)
        {
            ReleaseAllMediaLocked();
            _disposed = true;
        }
    }
}
