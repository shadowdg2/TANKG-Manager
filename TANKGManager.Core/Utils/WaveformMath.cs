namespace TANKGManager.Core.Utils;

/// <summary>
/// Cálculos puros sobre picos de forma de onda (sem WPF e sem NAudio).
/// </summary>
public static class WaveformMath
{
    /// <summary>
    /// Escala os picos para que o maior valha 1. Músicas mixadas em volume baixo
    /// continuam com uma forma de onda legível. Silêncio total permanece zero.
    /// </summary>
    public static float[] Normalize(IReadOnlyList<float> peaks)
    {
        ArgumentNullException.ThrowIfNull(peaks);

        var result = new float[peaks.Count];
        var max = 0f;
        for (var i = 0; i < peaks.Count; i++)
            max = Math.Max(max, Math.Abs(peaks[i]));

        if (max <= 0f)
            return result;

        for (var i = 0; i < peaks.Count; i++)
            result[i] = Math.Clamp(Math.Abs(peaks[i]) / max, 0f, 1f);

        return result;
    }

    /// <summary>
    /// Reduz (ou estica) a lista de picos para uma quantidade de colunas de pixels.
    /// Cada coluna recebe o MAIOR pico do trecho que representa, para não "sumir" com ataques curtos.
    /// </summary>
    public static float[] ResampleToColumns(IReadOnlyList<float> peaks, int columns)
    {
        ArgumentNullException.ThrowIfNull(peaks);
        if (columns <= 0 || peaks.Count == 0)
            return [];

        var result = new float[columns];
        long count = peaks.Count;

        for (var c = 0; c < columns; c++)
        {
            var start = (int)(c * count / columns);
            var end = (int)Math.Max(start + 1, (c + 1) * count / columns);
            end = Math.Min(end, peaks.Count);

            var max = 0f;
            for (var i = start; i < end; i++)
                max = Math.Max(max, peaks[i]);
            result[c] = max;
        }

        return result;
    }
}
