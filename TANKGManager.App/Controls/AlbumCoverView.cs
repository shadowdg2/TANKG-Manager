using System.Collections.Concurrent;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace TANKGManager.App.Controls;

/// <summary>
/// Capa de álbum quadrada com cantos RETOS (sem CornerRadius, sem recorte arredondado).
/// Mostra um espaço reservado "♪" enquanto não há imagem (faixa sem capa ou ainda carregando).
/// </summary>
public sealed class AlbumCoverView : Grid
{
    public static readonly DependencyProperty ImagePathProperty = DependencyProperty.Register(
        nameof(ImagePath), typeof(string), typeof(AlbumCoverView),
        new PropertyMetadata(null, (d, _) => ((AlbumCoverView)d).UpdateImage()));

    /// <summary>Largura de decodificação em pixels (0 = automática: 2× a largura exibida).</summary>
    public static readonly DependencyProperty DecodePixelWidthProperty = DependencyProperty.Register(
        nameof(DecodePixelWidth), typeof(int), typeof(AlbumCoverView),
        new PropertyMetadata(0, (d, _) => ((AlbumCoverView)d).UpdateImage()));

    public string? ImagePath
    {
        get => (string?)GetValue(ImagePathProperty);
        set => SetValue(ImagePathProperty, value);
    }

    public int DecodePixelWidth
    {
        get => (int)GetValue(DecodePixelWidthProperty);
        set => SetValue(DecodePixelWidthProperty, value);
    }

    private static readonly Brush PlaceholderBackground = Frozen(Color.FromRgb(0x28, 0x28, 0x28));
    private static readonly Brush PlaceholderGlyph = Frozen(Color.FromRgb(0x6A, 0x6A, 0x6A));

    private readonly Image _image;

    public AlbumCoverView()
    {
        SnapsToDevicePixels = true;
        Children.Add(new Border
        {
            Background = PlaceholderBackground,
            Child = new Viewbox
            {
                Margin = new Thickness(6),
                Child = new TextBlock { Text = "♪", Foreground = PlaceholderGlyph }
            }
        });

        _image = new Image { Stretch = Stretch.UniformToFill };
        RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.HighQuality);
        Children.Add(_image);
        ClipToBounds = true; // corta excesso de capas não quadradas, mantendo o quadrado reto
    }

    private void UpdateImage()
    {
        var width = DecodePixelWidth > 0 ? DecodePixelWidth : (int)Math.Ceiling(double.IsNaN(Width) ? 128 : Width * 2);
        _image.Source = AlbumArtImageCache.Load(ImagePath, width);
    }

    private static Brush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}

/// <summary>
/// Cache de imagens já decodificadas, por caminho + largura. Evita decodificar a mesma capa
/// de novo a cada linha da lista ou a cada troca de tela.
/// </summary>
public static class AlbumArtImageCache
{
    private static readonly ConcurrentDictionary<(string Path, int Width), ImageSource?> Cache = new();

    public static ImageSource? Load(string? path, int decodePixelWidth)
    {
        if (string.IsNullOrWhiteSpace(path))
            return null;

        return Cache.GetOrAdd((path, decodePixelWidth), key =>
        {
            try
            {
                if (!File.Exists(key.Path)) return null;

                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.UriSource = new Uri(key.Path, UriKind.Absolute);
                bitmap.CacheOption = BitmapCacheOption.OnLoad;       // lê e libera o arquivo
                bitmap.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                if (key.Width > 0) bitmap.DecodePixelWidth = key.Width;
                bitmap.EndInit();
                bitmap.Freeze();
                return bitmap;
            }
            catch (Exception)
            {
                return null; // imagem inválida: fica o espaço reservado
            }
        });
    }
}
