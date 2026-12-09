using TANKGManager.Core.Models;

namespace TANKGManager.Core.Services;

/// <summary>
/// Motor de sincronização MIDI determinístico baseado na posição do áudio.
/// </summary>
public interface ISyncEngine
{
    SyncMode CurrentMode { get; }
    SyncStateSnapshot GetStateSnapshot();

    /// <summary>
    /// Carrega os mapeamentos da faixa atual e reinicia o estado de sincronização.
    /// </summary>
    Task LoadTrackMappingsAsync(Guid trackId);

    /// <summary>
    /// Carrega um mapa de presets específico da faixa (ex.: "Solo"). Trocar de mapa na mesma faixa
    /// mantém o último preset enviado, como ao recarregar a mesma faixa.
    /// </summary>
    Task LoadMapAsync(Guid trackId, Guid mapId);

    /// <summary>
    /// Define o modo de sincronização.
    /// </summary>
    void SetMode(SyncMode mode, long currentPositionMs, bool isPlaying);

    /// <summary>
    /// Processa a posição atual do áudio para resolver eventos e enviar comandos MIDI se necessário.
    /// </summary>
    void UpdatePosition(long currentPositionMs);

    /// <summary>
    /// Notifica que a reprodução iniciou.
    /// </summary>
    void OnPlaybackStarted(long currentPositionMs);

    /// <summary>
    /// Notifica que a reprodução foi pausada.
    /// </summary>
    void OnPlaybackPaused();

    /// <summary>
    /// Notifica que a reprodução foi retomada.
    /// </summary>
    void OnPlaybackResumed(long currentPositionMs);

    /// <summary>
    /// Notifica que um Seek foi concluído (pula eventos intermediários).
    /// </summary>
    void OnSeekCommitted(long targetPositionMs);

    /// <summary>
    /// Notifica que a música foi reiniciada (seek para 0ms).
    /// </summary>
    void OnRestart();
}
