using TANKGManager.Core.Models;

namespace TANKGManager.Core.Services;

/// <summary>
/// Contrato do serviço de importação individual de músicas para a biblioteca.
/// </summary>
public interface ITrackImportService
{
    Task<Track> ImportTrackAsync(string filePath, CancellationToken cancellationToken = default);
}
