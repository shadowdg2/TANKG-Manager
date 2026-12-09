using TANKGManager.Core.Models;

namespace TANKGManager.Core.Repositories;

/// <summary>
/// Contrato de persistência para músicas da biblioteca.
/// </summary>
public interface ITrackRepository
{
    Task<Track> AddAsync(Track track, CancellationToken cancellationToken = default);
    Task<Track?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<Track?> GetByFilePathAsync(string filePath, CancellationToken cancellationToken = default);
    Task<Track?> GetByFileHashAsync(string fileHash, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Track>> GetAllAsync(CancellationToken cancellationToken = default);
    Task UpdateAsync(Track track, CancellationToken cancellationToken = default);
    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Mesma afinação para várias músicas (null = sem afinação), numa transação.</summary>
    Task SetTuningAsync(IReadOnlyCollection<Guid> trackIds, string? tuning, CancellationToken cancellationToken = default);

    /// <summary>Grava o BPM (null = sem BPM) e a escolha de contagem antes do play de uma música.</summary>
    Task SetBpmAsync(Guid trackId, double? bpm, CountInMode countInMode, CancellationToken cancellationToken = default);
}
