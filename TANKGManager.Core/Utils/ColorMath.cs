using System.Globalization;

namespace TANKGManager.Core.Utils;

/// <summary>Cor RGB de 8 bits por canal.</summary>
public readonly record struct RgbColor(byte R, byte G, byte B);

/// <summary>Cor HSV: Matiz 0..360°, Saturação 0..1, Valor (brilho) 0..1.</summary>
public readonly record struct HsvColor(double H, double S, double V);

/// <summary>
/// Matemática de cores para a roda de seleção e o tema (sem dependência de WPF).
/// </summary>
public static class ColorMath
{
    public const string DefaultAccentHex = "#1DB954";

    public static RgbColor HsvToRgb(HsvColor hsv)
    {
        var h = ((hsv.H % 360) + 360) % 360;
        var s = Math.Clamp(hsv.S, 0, 1);
        var v = Math.Clamp(hsv.V, 0, 1);

        var c = v * s;
        var x = c * (1 - Math.Abs(h / 60 % 2 - 1));
        var m = v - c;

        var (r, g, b) = (int)(h / 60) switch
        {
            0 => (c, x, 0d),
            1 => (x, c, 0d),
            2 => (0d, c, x),
            3 => (0d, x, c),
            4 => (x, 0d, c),
            _ => (c, 0d, x)
        };

        return new RgbColor(ToByte(r + m), ToByte(g + m), ToByte(b + m));
    }

    public static HsvColor RgbToHsv(RgbColor rgb)
    {
        double r = rgb.R / 255d, g = rgb.G / 255d, b = rgb.B / 255d;
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var delta = max - min;

        double h = 0;
        if (delta > 0)
        {
            if (max == r) h = 60 * ((g - b) / delta % 6);
            else if (max == g) h = 60 * ((b - r) / delta + 2);
            else h = 60 * ((r - g) / delta + 4);
        }
        if (h < 0) h += 360;

        var s = max <= 0 ? 0 : delta / max;
        return new HsvColor(h, s, max);
    }

    /// <summary>Aceita "#RRGGBB", "RRGGBB" ou "#RGB".</summary>
    public static bool TryParseHex(string? text, out RgbColor color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(text)) return false;

        var hex = text.Trim().TrimStart('#');
        if (hex.Length == 3)
            hex = string.Concat(hex.Select(c => new string(c, 2)));
        if (hex.Length != 6) return false;

        if (!int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var value))
            return false;

        color = new RgbColor((byte)(value >> 16), (byte)(value >> 8 & 0xFF), (byte)(value & 0xFF));
        return true;
    }

    public static string ToHex(RgbColor color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";

    /// <summary>
    /// Luminância relativa (WCAG 2.x), 0 = preto, 1 = branco.
    /// </summary>
    public static double RelativeLuminance(RgbColor c)
    {
        static double Channel(byte v)
        {
            var s = v / 255d;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
    }

    /// <summary>
    /// Texto preto ou branco, o que tiver MAIOR contraste sobre a cor de fundo
    /// (ex.: verde Spotify → preto; azul escuro → branco).
    /// </summary>
    public static RgbColor GetContrastingForeground(RgbColor background)
    {
        var l = RelativeLuminance(background);
        var contrastWithBlack = (l + 0.05) / 0.05;
        var contrastWithWhite = 1.05 / (l + 0.05);
        return contrastWithBlack >= contrastWithWhite ? new RgbColor(0, 0, 0) : new RgbColor(255, 255, 255);
    }

    /// <summary>Clareia (amount &gt; 0) ou escurece (amount &lt; 0) misturando com branco/preto.</summary>
    public static RgbColor Adjust(RgbColor color, double amount)
    {
        amount = Math.Clamp(amount, -1, 1);
        var target = amount >= 0 ? 255d : 0d;
        var t = Math.Abs(amount);
        return new RgbColor(
            ToByte((color.R + (target - color.R) * t) / 255d),
            ToByte((color.G + (target - color.G) * t) / 255d),
            ToByte((color.B + (target - color.B) * t) / 255d));
    }

    /// <summary>Mistura linear entre duas cores: t = 0 → <paramref name="from"/>, t = 1 → <paramref name="to"/>.</summary>
    public static RgbColor Mix(RgbColor from, RgbColor to, double t)
    {
        t = Math.Clamp(t, 0, 1);
        return new RgbColor(
            ToByte((from.R + (to.R - from.R) * t) / 255d),
            ToByte((from.G + (to.G - from.G) * t) / 255d),
            ToByte((from.B + (to.B - from.B) * t) / 255d));
    }

    /// <summary>Versão discreta da cor de destaque (ex.: waveform), misturada com cinza escuro.</summary>
    public static RgbColor Muted(RgbColor accent) => Mix(new RgbColor(0x5A, 0x5A, 0x5A), accent, 0.3);

    /// <summary>
    /// Versão discreta da cor de destaque para o tema escolhido: no Claro, mistura com um cinza
    /// claro (o cinza escuro do tema Escuro pesaria demais sobre fundo branco).
    /// </summary>
    public static RgbColor Muted(RgbColor accent, bool lightTheme) =>
        lightTheme ? Mix(new RgbColor(0xB4, 0xB4, 0xB4), accent, 0.4) : Muted(accent);

    /// <summary>
    /// Converte um ponto relativo ao CENTRO da roda (y para baixo, como na tela) em Matiz/Saturação.
    /// Matiz 0° à direita, crescendo no sentido anti-horário. Saturação = distância / raio, limitada a 1.
    /// </summary>
    public static (double Hue, double Saturation) PointToHueSaturation(double dx, double dy, double radius)
    {
        if (radius <= 0) return (0, 0);

        var angle = Math.Atan2(-dy, dx) * 180 / Math.PI;
        if (angle < 0) angle += 360;
        var saturation = Math.Min(1, Math.Sqrt(dx * dx + dy * dy) / radius);
        return (angle, saturation);
    }

    /// <summary>Inverso de <see cref="PointToHueSaturation"/>: posição do seletor na roda.</summary>
    public static (double X, double Y) HueSaturationToPoint(double hue, double saturation, double radius)
    {
        var rad = hue * Math.PI / 180;
        var distance = Math.Clamp(saturation, 0, 1) * radius;
        return (Math.Cos(rad) * distance, -Math.Sin(rad) * distance);
    }

    private static byte ToByte(double unit) => (byte)Math.Clamp(Math.Round(unit * 255), 0, 255);
}
