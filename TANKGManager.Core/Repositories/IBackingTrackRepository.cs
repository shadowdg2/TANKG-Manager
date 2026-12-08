using TANKGManager.Core.Models;

namespace TANKGManager.Core.Repositories;

/// <summary>
/// Contrato de persistência das backing tracks vinculadas às músicas.
/// Remover um vínculo nunca apaga o arquivo no disco.
/// </summary>
public interface IBackingTrackRepository
{
    /// <summary>Adiciona um vínculo. Lança <c>DuplicateEntityException</c> se o mesmo arquivo já estiver vinculado à música.</summary>
    Task<BackingTrack> AddAsync(BackingTrack backingTrack, CancellationToken cancellationToken = default);

    Task<BackingTrack?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Backing tracks de uma música, da mais antiga para a mais nova.</summary>
    Task<IReadOnlyList<BackingTrack>> GetByTrackIdAsync(Guid trackId, CancellationToken cancellationToken = default);

    /// <summary>Todas as backing tracks (usado pela verificação de integridade e pelo selo "BT").</summary>
    Task<IReadOnlyList<BackingTrack>> GetAllAsync(CancellationToken cancellationToken = default);

    /// <summary>Atualiza arquivo, offset, volume, modo preferido e estado offline.</summary>
    Task UpdateAsync(BackingTrack backingTrack, CancellationToken cancellationToken = default);

    /// <summary>Remove somente o vínculo no banco.</summary>
    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}
