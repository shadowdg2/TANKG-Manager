namespace TANKGManager.Core.Models;

/// <summary>
/// Representa um dispositivo de saída MIDI disponível no Windows.
/// </summary>
public sealed record MidiOutputDevice(int DeviceIndex, string Name);
