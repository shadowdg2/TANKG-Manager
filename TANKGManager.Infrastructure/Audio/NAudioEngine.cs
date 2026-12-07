using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using TANKGManager.Core.Exceptions;
using TANKGManager.Core.Models;
using TANKGManager.Core.Services;
using CorePlaybackState = TANKGManager.Core.Models.PlaybackState;

namespace TANKGManager.Infrastructure.Audio;

/// <summary>
/// Motor de reprodução de áudio baseado em NAudio com WASAPI (compartilhado ou exclusivo/bit-perfect).
/// Atua como Master Clock expondo a posição real do stream de áudio em milissegundos.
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
                if (_audioFileReader is not null)
                {
                    _audioFileReader.Volume = value;
                }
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
            throw new AudioFileAccessException($"A música '{track.Title}' está marcada como mídia offline.");

        if (!File.Exists(track.FilePath))
            throw new AudioFileAccessException($"Arquivo de áudio não encontrado: '{track.FilePath}'.");

        if (!SupportedAudioFormats.IsSupported(track.FilePath))
            throw new UnsupportedAudioFormatException($"Formato de áudio não suportado: '{track.FilePath}'.");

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
                throw new AudioFileAccessException($"Falha ao abrir o arquivo de áudio '{track.FilePath}'.", ex);
            }
        }

        return Task.CompletedTask;
    }

    public void Play()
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

                _wasapiOut!.Play();
                State = CorePlaybackState.Playing;
            }
            catch (Exception ex)
            {
                ReleaseOutputLocked();
                State = CorePlaybackState.Stopped;
                errorMessage = $"Erro ao iniciar reprodução de áudio: {ex.Message}";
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
            _audioFileReader.Position = 0;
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
            _audioFileReader.CurrentTime = TimeSpan.FromMilliseconds(clampedMs);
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

        if (_exclusiveMode)
        {
            // Bit-perfect: formato exato do arquivo (mesma taxa e canais), sem o mixer do Windows.
            var plan = ExclusiveFormatPlanner.Choose(_audioFileReader, _sourceBitsPerSample,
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
                    description = $"Compartilhado (exclusivo indisponível: {ex.Message})";
                }
            }
            else
            {
                description = "Compartilhado (o dispositivo não aceita este formato em modo exclusivo)";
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
            description = "Compartilhado (mixer do Windows)";
        }

        if (wasapiOut is null)
        {
            wasapiOut = new WasapiOut(device, AudioClientShareMode.Shared, useEventSync: false, latency: WasapiLatencyMs);
            wasapiOut.Init(_audioFileReader);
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
                error = $"Dispositivo de áudio interrompido: {e.Exception.Message}";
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
            _outputDescription = null;
            _suppressPlaybackStopped = false;
        }
    }

    private void ReleaseAllMediaLocked()
    {
        ReleaseOutputLocked();

        if (_audioFileReader is not null)
        {
            _audioFileReader.Dispose();
            _audioFileReader = null;
        }

        CurrentTrackId = null;
        State = CorePlaybackState.Stopped;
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
