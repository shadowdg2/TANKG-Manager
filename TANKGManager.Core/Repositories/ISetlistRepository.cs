using TANKGManager.Core.Models;

namespace TANKGManager.Core.Repositories;

/// <summary>
/// Contrato de persistência para Setlists e ordenação de músicas associadas.
/// </summary>
public interface ISetlistRepository
{
    Task<Setlist> AddAsync(Setlist setlist, CancellationToken cancellationToken = default);
    Task<Setlist?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Setlist>> GetAllAsync(CancellationToken cancellationToken = default);
    Task UpdateAsync(Setlist setlist, CancellationToken cancellationToken = default);
    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);

    Task AddTrackAsync(Guid setlistId, Guid trackId, int? position = null, CancellationToken cancellationToken = default);
    Task RemoveTrackAsync(Guid setlistId, Guid trackId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<SetlistTrack>> GetTracksAsync(Guid setlistId, CancellationToken cancellationToken = default);
    Task ReorderTracksAsync(Guid setlistId, IReadOnlyList<Guid> orderedTrackIds, CancellationToken cancellationToken = default);
}
