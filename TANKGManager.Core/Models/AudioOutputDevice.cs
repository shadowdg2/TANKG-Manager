namespace TANKGManager.Core.Models;

/// <summary>
/// Representa um dispositivo de saída de áudio disponível no Windows.
/// </summary>
public sealed record AudioOutputDevice(
    string DeviceId,
    string Name,
    bool IsDefault);
