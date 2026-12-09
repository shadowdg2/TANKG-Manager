namespace TANKGManager.Core.Models;

/// <summary>
/// Medidas (em pixels independentes de dispositivo) de um cartão de álbum na grade, conforme o
/// zoom escolhido no slider da página de Álbuns.
/// </summary>
/// <param name="CardWidth">Largura total do cartão.</param>
/// <param name="CardPadding">Margem interna do cartão (em volta da capa e dos textos).</param>
/// <param name="CoverSize">Lado da capa quadrada (= largura do cartão menos a margem interna dos dois lados).</param>
/// <param name="Spacing">Espaço entre um cartão e o seguinte (à direita e embaixo).</param>
public sealed record AlbumGridLayout(double CardWidth, double CardPadding, double CoverSize, double Spacing)
{
    /// <summary>Menor zoom do slider (mais álbuns na tela).</summary>
    public const double MinZoom = 0.6;

    /// <summary>Maior zoom do slider (capas maiores).</summary>
    public const double MaxZoom = 1.3;

    /// <summary>Zoom padrão: o visual original (cartão de 190 px).</summary>
    public const double DefaultZoom = 1.0;

    private const double BaseCardWidth = 190;
    private const double BasePadding = 12;
    private const double BaseSpacing = 14;

    /// <summary>Deixa o zoom dentro do intervalo do slider; valores inválidos viram o padrão.</summary>
    public static double ClampZoom(double zoom) =>
        double.IsFinite(zoom) ? Math.Clamp(zoom, MinZoom, MaxZoom) : DefaultZoom;

    /// <summary>Medidas para um zoom (limitado a <see cref="MinZoom"/>..<see cref="MaxZoom"/>), arredondadas em pixels inteiros.</summary>
    public static AlbumGridLayout ForZoom(double zoom)
    {
        var z = ClampZoom(zoom);
        var width = Math.Round(BaseCardWidth * z);
        var padding = Math.Round(BasePadding * z);
        var spacing = Math.Round(BaseSpacing * z);
        return new AlbumGridLayout(width, padding, width - 2 * padding, spacing);
    }
}
