namespace TANKGManager.Core.Models;

/// <summary>Offset medido num trecho da música (para detectar deriva).</summary>
/// <param name="OriginalPositionMs">Meio do trecho, no tempo da original.</param>
/// <param name="OffsetMs">Offset da backing que alinha esse trecho.</param>
/// <param name="Confidence">0..1: quão claro foi o alinhamento desse trecho.</param>
public sealed record AlignmentSegment(long OriginalPositionMs, long OffsetMs, double Confidence);

/// <summary>
/// Resultado do alinhamento automático da backing (etapa 7E).
/// <see cref="OffsetMs"/> segue a regra de sempre: a backing toca em (tempo original + offset).
/// </summary>
public sealed record BackingAlignmentResult(
    long OffsetMs,
    double Confidence,
    IReadOnlyList<AlignmentSegment> Segments)
{
    /// <summary>Abaixo disso o app não aplica sozinho: mostra o valor e pergunta.</summary>
    public const double MinReliableConfidence = 0.5;

    /// <summary>Diferença de offset entre trechos a partir da qual a backing "deriva".</summary>
    public const long DriftThresholdMs = 40;

    public bool IsReliable => Confidence >= MinReliableConfidence;

    /// <summary>Trechos com alinhamento claro (os outros não entram na conta da deriva).</summary>
    public IReadOnlyList<AlignmentSegment> ReliableSegments =>
        Segments.Where(s => s.Confidence >= MinReliableConfidence).ToList();

    /// <summary>Maior diferença de offset entre os trechos confiáveis (0 se houver menos de dois).</summary>
    public long DriftMs
    {
        get
        {
            var reliable = ReliableSegments;
            return reliable.Count < 2 ? 0 : reliable.Max(s => s.OffsetMs) - reliable.Min(s => s.OffsetMs);
        }
    }

    /// <summary>O offset muda ao longo da música: um offset único não resolve (sugerir o mapa da backing).</summary>
    public bool HasDrift => DriftMs > DriftThresholdMs;
}
