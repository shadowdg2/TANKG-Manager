using System.Windows;
using System.Windows.Media;
using TANKGManager.Core.Utils;

namespace TANKGManager.App.Controls;

/// <summary>
/// Desenha a forma de onda (espelhada em torno do centro) a partir de picos normalizados.
/// Só desenha: a redução dos picos para a largura em pixels é feita por <see cref="WaveformMath"/>.
/// </summary>
public sealed class WaveformView : FrameworkElement
{
    public static readonly DependencyProperty PeaksProperty = DependencyProperty.Register(
        nameof(Peaks), typeof(float[]), typeof(WaveformView),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(
        nameof(Fill), typeof(Brush), typeof(WaveformView),
        new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));

    public float[]? Peaks
    {
        get => (float[]?)GetValue(PeaksProperty);
        set => SetValue(PeaksProperty, value);
    }

    public Brush Fill
    {
        get => (Brush)GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        var peaks = Peaks;
        var width = ActualWidth;
        var height = ActualHeight;
        if (peaks is null || peaks.Length == 0 || width < 1 || height < 1)
            return;

        var columns = WaveformMath.ResampleToColumns(peaks, (int)Math.Ceiling(width));
        var mid = height / 2;
        var amplitude = mid * 0.92;
        const double minBar = 0.5; // mantém um fio visível nos trechos de silêncio

        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(new Point(0, mid - Math.Max(minBar, columns[0] * amplitude)), isFilled: true, isClosed: true);
            for (var x = 1; x < columns.Length; x++)
                ctx.LineTo(new Point(x, mid - Math.Max(minBar, columns[x] * amplitude)), isStroked: false, isSmoothJoin: false);
            for (var x = columns.Length - 1; x >= 0; x--)
                ctx.LineTo(new Point(x, mid + Math.Max(minBar, columns[x] * amplitude)), isStroked: false, isSmoothJoin: false);
        }
        geometry.Freeze();

        dc.DrawGeometry(Fill, null, geometry);
    }
}
