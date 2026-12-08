using TANKGManager.Core.Models;

namespace TANKGManager.Core.Services;

/// <summary>
/// Contrato para verificação de mídia offline, relocalização e remoção segura de faixas da biblioteca.
/// </summary>
public interface ILibraryIntegrityService
{
    /// <summary>
    /// Verifica todas as faixas e backing tracks cadastradas e atualiza o estado IsOffline conforme a existência no disco.
    /// </summary>
    Task<LibraryIntegrityReport> VerifyLibraryAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Atualiza o caminho e hash de uma faixa preservando seu Id e relacionamentos.
    /// </summary>
    Task<Track> RelinkTrackAsync(Guid trackId, string newFilePath, CancellationToken cancellationToken = default);

    /// <summary>
    /// Aponta uma backing track para um novo arquivo (relocalizar), preservando offset, volume e modo.
    /// Aceita .mp3, .m4a, .wav e .flac; para .webm/.opus avisa que é preciso converter para MP3.
    /// </summary>
    Task<BackingTrack> RelinkBackingTrackAsync(Guid backingTrackId, string newFilePath, CancellationToken cancellationToken = default);

    /// <summary>
    /// Remove a faixa apenas da biblioteca local (com seus vínculos de backing), nunca excluindo ou alterando arquivos no disco.
    /// </summary>
    Task RemoveTrackAsync(Guid trackId, CancellationToken cancellationToken = default);
}
