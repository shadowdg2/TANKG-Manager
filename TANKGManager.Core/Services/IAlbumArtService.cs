using TANKGManager.Core.Models;

namespace TANKGManager.Core.Services;

/// <summary>
/// Fornece a capa do álbum embutida nos metadados de uma faixa.
/// </summary>
public interface IAlbumArtService
{
    /// <summary>
    /// Devolve o caminho de um arquivo de imagem local (cache) com a capa da faixa,
    /// ou null se a faixa não tiver capa embutida ou estiver offline.
    /// </summary>
    Task<string?> GetAlbumArtPathAsync(Track track, CancellationToken cancellationToken = default);
}
