using TANKGManager.Core.Models;
using TANKGManager.Core.Repositories;

namespace TANKGManager.Core.Services;

/// <summary>
/// Implementação do motor de sincronização MIDI determinístico.
/// </summary>
public sealed class SyncEngine : ISyncEngine
{
    private readonly IMidiService _midiService;
    private readonly IMappingRepository _mappingRepository;
    
    private List<MappingEvent> _mappings = [];
    private Guid? _currentTrackId;
    
    public SyncMode CurrentMode { get; private set; } = SyncMode.Disabled;
    public MappingEvent? ActiveEvent { get; private set; }
    public MappingEvent? NextEvent { get; private set; }
    public int? LastSentProgramNumber { get; private set; }
    public bool HasInitialPreset { get; private set; }

    public SyncEngine(IMidiService midiService, IMappingRepository mappingRepository)
    {
        _midiService = midiService ?? throw new ArgumentNullException(nameof(midiService));
        _mappingRepository = mappingRepository ?? throw new ArgumentNullException(nameof(mappingRepository));
    }

    public SyncStateSnapshot GetStateSnapshot()
    {
        return new SyncStateSnapshot(
            CurrentMode,
            ActiveEvent,
            NextEvent,
            LastSentProgramNumber,
            HasInitialPreset);
    }

    public Task LoadTrackMappingsAsync(Guid trackId) =>
        LoadAsync(trackId, () => _mappingRepository.GetByTrackIdAsync(trackId));

    public Task LoadMapAsync(Guid trackId, Guid mapId) =>
        LoadAsync(trackId, () => _mappingRepository.GetByMapIdAsync(mapId));

    private async Task LoadAsync(Guid trackId, Func<Task<IReadOnlyList<MappingEvent>>> loadEvents)
    {
        // Recarregar a MESMA faixa (ex.: após editar um marcador no Timeline Editor) preserva
        // o último PC enviado: a pedaleira já está nesse preset, então não há motivo para reenviá-lo.
        // Trocar de faixa reinicia a deduplicação.
        var isSameTrack = _currentTrackId == trackId;
        _currentTrackId = trackId;
        _mappings = (await loadEvents())
            .OrderBy(m => m.TimestampMs)
            .ToList();

        HasInitialPreset = _mappings.Any(m => m.TimestampMs == 0);
        if (!isSameTrack)
        {
            LastSentProgramNumber = null;
        }
        ActiveEvent = null;
        NextEvent = _mappings.FirstOrDefault();

        // Regra 3: Se a faixa nova não tiver preset em 00:00 e o modo atual for Automatic, rebaixa.
        if (!HasInitialPreset && CurrentMode == SyncMode.Automatic)
        {
            CurrentMode = SyncMode.Rehearsal;
        }
    }

    public void SetMode(SyncMode mode, long currentPositionMs, bool isPlaying)
    {
        // Regra 1: Preset inicial obrigatório para modo Automatic.
        if (mode == SyncMode.Automatic)
        {
            if (!HasInitialPreset || _currentTrackId == null)
            {
                throw new InvalidOperationException("Não é possível ativar o modo Automático sem um preset inicial em 00:00.");
            }
        }

        var oldMode = CurrentMode;
        CurrentMode = mode;

        if (mode == SyncMode.Disabled)
        {
            // Regra 10: Para Disabled, limpa estado sem enviar comando.
            ActiveEvent = null;
            NextEvent = _mappings.FirstOrDefault(m => m.TimestampMs > currentPositionMs);
            LastSentProgramNumber = null;
        }
        else if (oldMode != mode)
        {
            // De Rehearsal para Automatic (ou Disabled para Automatic/Rehearsal)
            UpdateState(currentPositionMs);
            
            // Regra 10: ao entrar em Automatic, sincroniza e envia imediatamente o preset da posição atual
            // (mesmo parado: a pedaleira já fica no preset certo antes da primeira nota).
            if (mode == SyncMode.Automatic)
            {
                SendActiveEventIfChanged();
            }
        }
    }

    public void UpdatePosition(long currentPositionMs)
    {
        if (CurrentMode == SyncMode.Disabled || _mappings.Count == 0)
            return;

        UpdateState(currentPositionMs);

        // Envia sempre que o preset devido for diferente do último enviado (deduplicação por PC),
        // e não apenas quando o evento ativo muda. Isso garante o preset de 00:00 quando o modo
        // Automático é ligado com a música parada no início e depois o usuário dá Play.
        if (CurrentMode == SyncMode.Automatic)
        {
            SendActiveEventIfChanged();
        }
    }

    public void OnPlaybackStarted(long currentPositionMs)
    {
        UpdateState(currentPositionMs);
        if (CurrentMode == SyncMode.Automatic)
        {
            SendActiveEventIfChanged();
        }
    }

    public void OnPlaybackPaused()
    {
        // Regra 5: Mantém o preset atual, não envia comando.
    }

    public void OnPlaybackResumed(long currentPositionMs)
    {
        UpdateState(currentPositionMs);
        if (CurrentMode == SyncMode.Automatic)
        {
            // Regra 6: Não reenvia se for igual ao LastSentProgramNumber (SendActiveEventIfChanged já faz isso).
            SendActiveEventIfChanged();
        }
    }

    public void OnSeekCommitted(long targetPositionMs)
    {
        // Regra 8: Salta diretamente para a avaliação, nunca disparando intermediários.
        UpdateState(targetPositionMs);
        if (CurrentMode == SyncMode.Automatic)
        {
            SendActiveEventIfChanged();
        }
    }

    public void OnRestart()
    {
        // Regra 9: Equivalente a seek para 0ms.
        OnSeekCommitted(0);
    }

    /// <summary>
    /// Resolve ActiveEvent e NextEvent para a posição dada.
    /// Retorna verdadeiro se o ActiveEvent mudou.
    /// </summary>
    private bool UpdateState(long positionMs)
    {
        var oldActive = ActiveEvent;
        
        // Encontra o último evento com TimestampMs <= positionMs
        ActiveEvent = _mappings.LastOrDefault(m => m.TimestampMs <= positionMs);
        
        // Encontra o próximo evento após a posição atual
        NextEvent = _mappings.FirstOrDefault(m => m.TimestampMs > positionMs);

        return !ReferenceEquals(oldActive, ActiveEvent);
    }

    private void SendActiveEventIfChanged()
    {
        if (ActiveEvent == null || !ActiveEvent.ProgramNumber.HasValue)
            return;

        var prog = ActiveEvent.ProgramNumber.Value;
        if (prog != LastSentProgramNumber)
        {
            _midiService.SendProgramChange(ActiveEvent.Bank!.Value, ActiveEvent.Position!.Value);
            LastSentProgramNumber = prog;
        }
    }
}
