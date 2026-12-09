namespace TANKGManager.Core.Models;

/// <summary>
/// Tipos de mensagens MIDI suportados ou planejados para eventos de mapeamento.
/// </summary>
public enum MidiActionType
{
    ProgramChange = 0,
    ControlChange = 1
}

/// <summary>
/// Modelo conceitual de um evento de troca de preset associado a uma música.
/// </summary>
public sealed class MappingEvent
{
    public Guid Id { get; }
    public Guid TrackId { get; }

    /// <summary>
    /// Mapa de presets ao qual o evento pertence. Nulo só ao criar sem mapa definido: o
    /// repositório coloca o evento no mapa ativo da música.
    /// </summary>
    public Guid? MapId { get; }

    public long TimestampMs { get; }
    public MidiActionType ActionType { get; }
    public int? Bank { get; }
    public int? Position { get; }

    /// <summary>
    /// Retorna o valor Program Change (0 a 35) correspondente ao banco (1..9) e posição (1..4).
    /// </summary>
    public int? ProgramNumber =>
        Bank.HasValue && Position.HasValue
            ? (Bank.Value - 1) * 4 + (Position.Value - 1)
            : null;

    public MappingEvent(
        Guid id,
        Guid trackId,
        long timestampMs,
        MidiActionType actionType,
        int? bank,
        int? position,
        Guid? mapId = null)
    {
        if (id == Guid.Empty)
            throw new ArgumentException("O Id do evento não pode ser vazio.", nameof(id));
        if (trackId == Guid.Empty)
            throw new ArgumentException("O Id da música não pode ser vazio.", nameof(trackId));
        if (timestampMs < 0)
            throw new ArgumentOutOfRangeException(nameof(timestampMs), "O timestamp não pode ser negativo.");
        if (bank is < 1 or > 9)
            throw new ArgumentOutOfRangeException(nameof(bank), "O banco da TANK-G deve estar entre 1 e 9.");
        if (position is < 1 or > 4)
            throw new ArgumentOutOfRangeException(nameof(position), "A posição do preset deve estar entre 1 e 4.");
        if (bank.HasValue != position.HasValue)
            throw new ArgumentException("Banco e posição devem ser informados juntos ou ambos nulos.");

        Id = id;
        TrackId = trackId;
        TimestampMs = timestampMs;
        ActionType = actionType;
        Bank = bank;
        Position = position;
        MapId = mapId == Guid.Empty ? null : mapId;
    }

    /// <summary>Cópia do evento em outro mapa.</summary>
    public MappingEvent WithMapId(Guid mapId) => new(Id, TrackId, TimestampMs, ActionType, Bank, Position, mapId);

    /// <summary>Cópia com novo Id (para duplicar um mapa).</summary>
    public MappingEvent CopyToMap(Guid mapId) => new(Guid.NewGuid(), TrackId, TimestampMs, ActionType, Bank, Position, mapId);
}
