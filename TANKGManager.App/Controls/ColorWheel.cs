using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TANKGManager.Core.Utils;

namespace TANKGManager.App.Controls;

/// <summary>
/// Roda de cores (Matiz = ângulo, Saturação = distância do centro).
///
/// O controle só desenha e lê o mouse; a matemática de cor (HSV → RGB e ponto ↔ matiz/saturação)
/// fica no <see cref="ColorMath"/> do Core. O brilho (Value) escurece a roda inteira para que a
/// pré-visualização corresponda exatamente à cor escolhida.
/// </summary>
public sealed class ColorWheel : FrameworkElement
{
    public static readonly DependencyProperty HueProperty = DependencyProperty.Register(
        nameof(Hue), typeof(double), typeof(ColorWheel),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty SaturationProperty = DependencyProperty.Register(
        nameof(Saturation), typeof(double), typeof(ColorWheel),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(ColorWheel),
        new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((ColorWheel)d)._wheelBitmap = null));

    public double Hue { get => (double)GetValue(HueProperty); set => SetValue(HueProperty, value); }
    public double Saturation { get => (double)GetValue(SaturationProperty); set => SetValue(SaturationProperty, value); }
    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }

    private WriteableBitmap? _wheelBitmap;
    private int _bitmapSize;

    private static readonly Pen OuterRingPen = FrozenPen(Color.FromRgb(0x33, 0x33, 0x33), 1);
    private static readonly Pen SelectorOuterPen = FrozenPen(Colors.Black, 4);
    private static readonly Pen SelectorInnerPen = FrozenPen(Colors.White, 2);

    public ColorWheel()
    {
        Cursor = Cursors.Cross;
        Focusable = true;
    }

    private double Radius => Math.Max(0, Math.Min(ActualWidth, ActualHeight) / 2 - 1);
    private Point Center => new(ActualWidth / 2, ActualHeight / 2);

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 220 : availableSize.Width,
            double.IsInfinity(availableSize.Height) ? 220 : availableSize.Height);

    protected override void OnRender(DrawingContext dc)
    {
        var radius = Radius;
        if (radius <= 0) return;

        var size = (int)Math.Ceiling(radius * 2);
        if (_wheelBitmap is null || _bitmapSize != size)
        {
            _wheelBitmap = RenderWheel(size, Value);
            _bitmapSize = size;
        }

        var center = Center;
        dc.DrawImage(_wheelBitmap, new Rect(center.X - radius, center.Y - radius, size, size));
        dc.DrawEllipse(null, OuterRingPen, center, radius, radius);

        // Seletor: anel branco com contorno preto (visível em qualquer cor)
        var (x, y) = ColorMath.HueSaturationToPoint(Hue, Saturation, radius);
        var selector = new Point(center.X + x, center.Y + y);
        dc.DrawEllipse(null, SelectorOuterPen, selector, 8, 8);
        dc.DrawEllipse(null, SelectorInnerPen, selector, 8, 8);
    }

    /// <summary>Gera a imagem da roda pixel a pixel (BGRA). Fora do círculo fica transparente.</summary>
    private static WriteableBitmap RenderWheel(int size, double value)
    {
        var bitmap = new WriteableBitmap(size, size, 96, 96, PixelFormats.Bgra32, null);
        var pixels = new byte[size * size * 4];
        var radius = size / 2.0;

        for (var py = 0; py < size; py++)
        {
            for (var px = 0; px < size; px++)
            {
                var dx = px + 0.5 - radius;
                var dy = py + 0.5 - radius;
                var distance = Math.Sqrt(dx * dx + dy * dy);
                if (distance > radius) continue;

                var (hue, saturation) = ColorMath.PointToHueSaturation(dx, dy, radius);
                var rgb = ColorMath.HsvToRgb(new HsvColor(hue, saturation, value));

                // Suaviza a borda (anti-aliasing simples de 1 px)
                var alpha = Math.Clamp(radius - distance, 0, 1);
                var i = (py * size + px) * 4;
                pixels[i] = (byte)(rgb.B * alpha);
                pixels[i + 1] = (byte)(rgb.G * alpha);
                pixels[i + 2] = (byte)(rgb.R * alpha);
                pixels[i + 3] = (byte)(255 * alpha);
            }
        }

        bitmap.WritePixels(new Int32Rect(0, 0, size, size), pixels, size * 4, 0);
        bitmap.Freeze();
        return bitmap;
    }

    #region Mouse

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Focus();
        CaptureMouse();
        UpdateFromPoint(e.GetPosition(this));
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (IsMouseCaptured) UpdateFromPoint(e.GetPosition(this));
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (IsMouseCaptured) ReleaseMouseCapture();
    }

    private void UpdateFromPoint(Point point)
    {
        var radius = Radius;
        if (radius <= 0) return;

        var center = Center;
        var (hue, saturation) = ColorMath.PointToHueSaturation(point.X - center.X, point.Y - center.Y, radius);
        Hue = hue;
        Saturation = saturation;
    }

    #endregion

    private static Pen FrozenPen(Color color, double thickness)
    {
        var pen = new Pen(new SolidColorBrush(color), thickness);
        pen.Freeze();
        return pen;
    }
}
