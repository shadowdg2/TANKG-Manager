namespace TANKGManager.Core.Models;

/// <summary>
/// Modos de operação da sincronização MIDI.
/// </summary>
public enum SyncMode
{
    /// <summary>
    /// Acompanha a música e envia comandos MIDI para a pedaleira.
    /// Requer um preset inicial em 00:00.
    /// </summary>
    Automatic = 0,

    /// <summary>
    /// Acompanha os eventos visualmente na interface, mas não envia comandos MIDI.
    /// </summary>
    Rehearsal = 1,

    /// <summary>
    /// Reprodução de áudio sem sincronização ou visualização de eventos MIDI.
    /// </summary>
    Disabled = 2
}

/// <summary>
/// Instantâneo do estado atual do motor de sincronização.
/// </summary>
public sealed record SyncStateSnapshot(
    SyncMode CurrentMode,
    MappingEvent? ActiveEvent,
    MappingEvent? NextEvent,
    int? LastSentProgramNumber,
    bool HasInitialPreset);
