using TANKGManager.Core.Utils;

namespace TANKGManager.Core.Models;

/// <summary>
/// Preferências do usuário salvas entre execuções (settings.json).
/// </summary>
/// <param name="AccentColorHex">Cor de destaque "#RRGGBB".</param>
/// <param name="Volume">Posição da barra de volume (0..1, escala perceptual).</param>
/// <param name="MidiDeviceName">Última interface MIDI conectada (reconectada ao abrir o app).</param>
/// <param name="ExclusiveMode">Reprodução bit-perfect (WASAPI exclusivo).</param>
public sealed record AppSettings(
    string AccentColorHex,
    double Volume = 1.0,
    string? MidiDeviceName = null,
    bool ExclusiveMode = false)
{
    public static AppSettings Default { get; } = new(ColorMath.DefaultAccentHex);
}
