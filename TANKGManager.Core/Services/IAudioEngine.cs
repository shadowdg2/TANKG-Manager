using TANKGManager.Core.Models;

namespace TANKGManager.Core.Services;

/// <summary>
/// Contrato do motor de reprodução de áudio e relógio mestre (Master Clock).
/// </summary>
public interface IAudioEngine : IDisposable
{
    PlaybackState State { get; }
    long CurrentPositionMs { get; }
    long TotalDurationMs { get; }
    float Volume { get; set; }
    Guid? CurrentTrackId { get; }
    string? SelectedDeviceId { get; }

    /// <summary>
    /// Modo bit-perfect (WASAPI exclusivo, como no foobar2000): o app usa a placa de som com
    /// exclusividade e envia as amostras na taxa original do arquivo, sem o mixer do Windows.
    /// A troca vale imediatamente (a reprodução continua de onde estava).
    /// </summary>
    bool ExclusiveMode { get; set; }

    /// <summary>Descrição da saída atual, ex.: "Bit-perfect · 44,1 kHz · 16 bits". Nulo sem saída ativa.</summary>
    string? OutputDescription { get; }

    event EventHandler? TrackEnded;
    event EventHandler<string>? PlaybackError;

    IReadOnlyList<AudioOutputDevice> GetOutputDevices();
    void SelectOutputDevice(string? deviceId);
    Task LoadAsync(Track track);
    void Play();
    void Pause();
    void Stop();
    void Seek(long positionMs);
}
