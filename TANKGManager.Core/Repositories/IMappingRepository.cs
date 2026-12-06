using TANKGManager.Core.Models;

namespace TANKGManager.Core.Repositories;

/// <summary>
/// Contrato para persistência e consulta de eventos de mapeamento MIDI.
/// </summary>
public interface IMappingRepository
{
    /// <summary>
    /// Retorna todos os eventos de mapeamento de uma faixa, ordenados por TimestampMs ascendente.
    /// </summary>
    Task<IReadOnlyList<MappingEvent>> GetByTrackIdAsync(Guid trackId);

    /// <summary>
    /// Adiciona um novo evento de mapeamento.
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
    /// Substitui todos os mapeamentos de uma faixa por uma nova lista.
    /// Útil para salvar alterações em lote do Timeline Editor.
    /// </summary>
    Task ReplaceTrackMappingsAsync(Guid trackId, IEnumerable<MappingEvent> newMappings);
}
