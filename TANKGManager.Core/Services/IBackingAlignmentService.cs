using TANKGManager.Core.Models;

namespace TANKGManager.Core.Services;

/// <summary>
/// Mede sozinho o offset da backing comparando os dois arquivos (bateria e baixo existem nos dois).
/// Só lê os arquivos: não toca nem altera nada.
/// </summary>
public interface IBackingAlignmentService
{
    /// <summary>
    /// Analisa a original e a backing. <paramref name="progress"/> vai de 0 a 1.
    /// Lança <see cref="OperationCanceledException"/> se cancelado e <see cref="InvalidOperationException"/>
    /// se algum arquivo não puder ser lido.
    /// </summary>
    Task<BackingAlignmentResult> AnalyzeAsync(
        string originalPath,
        string backingPath,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default);
}
