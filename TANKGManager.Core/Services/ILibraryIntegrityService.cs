using TANKGManager.Core.Models;

namespace TANKGManager.Core.Services;

/// <summary>
/// Contrato para verificação de mídia offline, relocalização e remoção segura de faixas da biblioteca.
/// </summary>
public interface ILibraryIntegrityService
{
    /// <summary>
    /// Verifica todas as faixas cadastradas e atualiza o estado IsOffline conforme a existência no disco.
    /// </summary>
    Task<LibraryIntegrityReport> VerifyLibraryAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Atualiza o caminho e hash de uma faixa preservando seu Id e relacionamentos.
    /// </summary>
    Task<Track> RelinkTrackAsync(Guid trackId, string newFilePath, CancellationToken cancellationToken = default);

    /// <summary>
    /// Remove a faixa apenas da biblioteca local, nunca excluindo ou alterando o arquivo físico no disco.
    /// </summary>
    Task RemoveTrackAsync(Guid trackId, CancellationToken cancellationToken = default);
}
