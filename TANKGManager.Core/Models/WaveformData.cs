namespace TANKGManager.Core.Models;

/// <summary>
/// Forma de onda resumida de uma faixa: picos normalizados (0..1) distribuídos
/// uniformemente do início ao fim da música.
/// </summary>
/// <param name="Peaks">Picos de amplitude normalizados (0..1), em ordem temporal.</param>
/// <param name="DurationMs">Duração total da faixa decodificada.</param>
public sealed record WaveformData(float[] Peaks, long DurationMs);
