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
