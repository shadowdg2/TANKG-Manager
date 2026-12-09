using TANKGManager.Core.Utils;

namespace TANKGManager.Core.Models;

/// <summary>
/// Preferências do usuário salvas entre execuções (settings.json).
/// </summary>
/// <param name="AccentColorHex">Cor de destaque "#RRGGBB".</param>
/// <param name="Volume">Posição da barra de volume (0..1, escala perceptual).</param>
/// <param name="MidiDeviceName">Última interface MIDI conectada (reconectada ao abrir o app).</param>
/// <param name="ExclusiveMode">Reprodução bit-perfect (WASAPI exclusivo).</param>
/// <param name="Language">Idioma escolhido ("pt", "en"...). Nulo = idioma do sistema.</param>
/// <param name="BackingStartMode">
/// Como começam as músicas com backing track (biblioteca e setlists) quando o usuário ainda não
/// escolheu Original/Backing naquela música.
/// </param>
/// <param name="Theme">Tema visual: Escuro, Claro ou seguir o Windows.</param>
/// <param name="CountIn">Contagem de um compasso antes do play (null = padrão: desligada, os três momentos marcados).</param>
/// <param name="AlbumZoom">Zoom das capas na página de Álbuns (slider; 1 = tamanho original).</param>
public sealed record AppSettings(
    string AccentColorHex,
    double Volume = 1.0,
    string? MidiDeviceName = null,
    bool ExclusiveMode = false,
    string? Language = null,
    AudioSourceMode BackingStartMode = AudioSourceMode.Backing,
    double AlbumZoom = AlbumGridLayout.DefaultZoom,
    AppTheme Theme = AppTheme.Dark,
    CountInOptions? CountIn = null,
    bool ShowBpm = true)
{
    /// <summary>Opções da contagem, nunca nulas.</summary>
    public CountInOptions CountInOrDefault => CountIn ?? CountInOptions.Default;

    public static AppSettings Default { get; } = new(ColorMath.DefaultAccentHex);
}
