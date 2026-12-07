using System.Globalization;

namespace TANKGManager.Core.Utils;

/// <summary>
/// Cálculos puros da linha do tempo (Timeline Editor).
/// Converte entre tempo da música (ms) e coordenada horizontal (pixels),
/// e formata/interpreta timestamps digitados pelo usuário.
/// Não depende de WPF: pode ser testado isoladamente.
/// </summary>
public static class TimelineMath
{
    /// <summary>
    /// Converte uma coordenada X (pixels) em timestamp (ms), proporcional à largura do componente.
    /// Resultado sempre limitado a [0, totalMs]. Retorna 0 se largura ou duração forem inválidas.
    /// </summary>
    public static long PixelsToMs(double x, long totalMs, double width)
    {
        if (totalMs <= 0 || width <= 0 || double.IsNaN(width) || double.IsNaN(x))
            return 0;

        var ratio = Math.Clamp(x / width, 0d, 1d);
        return Math.Clamp((long)Math.Round(ratio * totalMs), 0, totalMs);
    }

    /// <summary>
    /// Converte um timestamp (ms) em coordenada X (pixels).
    /// Resultado sempre limitado a [0, width]. Retorna 0 se largura ou duração forem inválidas.
    /// </summary>
    public static double MsToPixels(long ms, long totalMs, double width)
    {
        if (totalMs <= 0 || width <= 0 || double.IsNaN(width))
            return 0;

        var clampedMs = Math.Clamp(ms, 0, totalMs);
        return (double)clampedMs / totalMs * width;
    }

    /// <summary>
    /// Limita um timestamp ao intervalo válido [0, totalMs].
    /// Se a duração for desconhecida (&lt;= 0), apenas impede valores negativos.
    /// </summary>
    public static long ClampTimestamp(long ms, long totalMs)
        => totalMs > 0 ? Math.Clamp(ms, 0, totalMs) : Math.Max(0, ms);

    private static readonly long[] TickCandidatesMs =
        [1_000, 2_000, 5_000, 10_000, 15_000, 30_000, 60_000, 120_000, 300_000, 600_000];

    /// <summary>
    /// Escolhe o menor intervalo "redondo" entre marcas da régua que mantenha
    /// pelo menos <paramref name="minPixelsBetweenTicks"/> pixels entre elas.
    /// Retorna 0 se não houver como desenhar a régua.
    /// </summary>
    public static long GetTickIntervalMs(long totalMs, double width, double minPixelsBetweenTicks = 60)
    {
        if (totalMs <= 0 || width <= 0 || minPixelsBetweenTicks <= 0)
            return 0;

        foreach (var candidate in TickCandidatesMs)
        {
            if (MsToPixelsUnclamped(candidate, totalMs, width) >= minPixelsBetweenTicks)
                return candidate;
        }

        return TickCandidatesMs[^1];
    }

    private static double MsToPixelsUnclamped(long ms, long totalMs, double width)
        => (double)ms / totalMs * width;

    /// <summary>
    /// Formata ms como "mm:ss.fff" (ex.: 75250 → "01:15.250").
    /// </summary>
    public static string FormatTimestamp(long ms)
    {
        var ts = TimeSpan.FromMilliseconds(Math.Max(0, ms));
        return $"{(int)ts.TotalMinutes:00}:{ts.Seconds:00}.{ts.Milliseconds:000}";
    }

    /// <summary>
    /// Rótulo compacto para as marcas da régua (ex.: 75000 → "1:15").
    /// </summary>
    public static string FormatRulerLabel(long ms)
    {
        var totalSeconds = Math.Max(0, ms) / 1000;
        return $"{totalSeconds / 60}:{totalSeconds % 60:00}";
    }

    /// <summary>
    /// Interpreta um timestamp digitado pelo usuário. Aceita:
    /// "mm:ss", "mm:ss.f", "mm:ss.ff", "mm:ss.fff" ou um número inteiro de milissegundos ("75250").
    /// </summary>
    public static bool TryParseTimestamp(string? text, out long ms)
    {
        ms = 0;
        if (string.IsNullOrWhiteSpace(text))
            return false;

        var value = text.Trim().Replace(',', '.');

        // Somente dígitos: milissegundos
        if (!value.Contains(':'))
        {
            if (long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var rawMs))
            {
                ms = rawMs;
                return true;
            }
            return false;
        }

        var parts = value.Split(':');
        if (parts.Length != 2)
            return false;

        if (!int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var minutes))
            return false;

        var secondsParts = parts[1].Split('.');
        if (secondsParts.Length > 2)
            return false;

        if (!int.TryParse(secondsParts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var seconds) || seconds > 59)
            return false;

        var millis = 0;
        if (secondsParts.Length == 2)
        {
            var fraction = secondsParts[1];
            if (fraction.Length is 0 or > 3)
                return false;
            if (!int.TryParse(fraction, NumberStyles.None, CultureInfo.InvariantCulture, out var f))
                return false;
            // ".5" = 500ms, ".25" = 250ms, ".125" = 125ms
            millis = f * (int)Math.Pow(10, 3 - fraction.Length);
        }

        ms = (minutes * 60_000L) + (seconds * 1_000L) + millis;
        return true;
    }

    /// <summary>
    /// Código curto do preset TANK-G: Banco 1..9 + Posição A..D (ex.: "4B").
    /// </summary>
    public static string FormatPresetCode(int? bank, int? position)
    {
        if (bank is null || position is null || position < 1 || position > 4)
            return "?";
        return $"{bank}{(char)('A' + position.Value - 1)}";
    }
}
