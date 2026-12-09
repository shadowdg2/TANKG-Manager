namespace TANKGManager.Core.Services;

/// <summary>Resultado da detecção: BPM sugerido (uma casa decimal) e confiança de 0 a 1.</summary>
public sealed record BpmDetectionResult(double Bpm, double Confidence)
{
    /// <summary>Abaixo disso a sugestão é mostrada com aviso para conferir.</summary>
    public const double LowConfidence = 0.35;

    public bool IsReliable => Confidence >= LowConfidence;
}

/// <summary>
/// Sugere o BPM de uma música analisando os ataques (mesmo envelope do alinhamento automático da 7E).
/// Só lê o arquivo. O usuário confirma ou corrige o valor (inclusive metade/dobro).
/// </summary>
public interface IBpmDetectionService
{
    /// <summary>
    /// Analisa o arquivo. <paramref name="progress"/> vai de 0 a 1. Lança
    /// <see cref="OperationCanceledException"/> se cancelado e <see cref="InvalidOperationException"/>
    /// se o arquivo não puder ser lido ou não tiver pulsação reconhecível.
    /// </summary>
    Task<BpmDetectionResult> DetectAsync(string filePath, IProgress<double>? progress = null, CancellationToken cancellationToken = default);
}
