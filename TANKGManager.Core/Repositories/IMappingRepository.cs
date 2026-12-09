using TANKGManager.Core.Models;

namespace TANKGManager.Core.Repositories;

/// <summary>
/// Contrato para persistência e consulta de eventos de mapeamento MIDI.
/// </summary>
public interface IMappingRepository
{
    /// <summary>
    /// Retorna os eventos do mapa ATIVO da faixa (o que toca por padrão), ordenados por TimestampMs.
    /// </summary>
    Task<IReadOnlyList<MappingEvent>> GetByTrackIdAsync(Guid trackId);

    /// <summary>
    /// Retorna os eventos de um mapa de presets, ordenados por TimestampMs.
    /// </summary>
    Task<IReadOnlyList<MappingEvent>> GetByMapIdAsync(Guid mapId);

    /// <summary>
    /// Adiciona um novo evento de mapeamento. Sem <see cref="MappingEvent.MapId"/>, entra no
    /// mapa ativo da música (criado se ainda não existir). Retorna o evento com o mapa definido.
    /// </summary>
    Task<MappingEvent> AddAsync(MappingEvent mappingEvent);

    /// <summary>
    /// Atualiza um evento de mapeamento existente.
    /// </summary>
    Task UpdateAsync(MappingEvent mappingEvent);

    /// <summary>
    /// Remove um evento de mapeamento pelo seu Id.
    /// </summary>
    Task DeleteAsync(Guid id);

    /// <summary>
    /// Substitui os eventos do mapa ativo de uma faixa por uma nova lista.
    /// Útil para salvar alterações em lote do Timeline Editor.
    /// </summary>
    Task ReplaceTrackMappingsAsync(Guid trackId, IEnumerable<MappingEvent> newMappings);
}
