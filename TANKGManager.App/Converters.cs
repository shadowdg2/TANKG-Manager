using System.Globalization;
using System.Windows;
using System.Windows.Data;
using TANKGManager.Core.Localization;
using TANKGManager.Core.Models;

namespace TANKGManager.App;

public sealed class BoolToTextConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var parts = parameter.ToString()!.Split('|');
        return (bool)value ? parts[0] : parts[1];
    }
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotImplementedException();
}

/// <summary>Nome do modo de sincronização no idioma atual (Automático, Ensaio, Desativado...).</summary>
/// <remarks>
/// Usado num MultiBinding: o 1º valor é o modo; o 2º é uma ligação a <see cref="Loc.Strings"/>
/// que só existe para o texto ser recalculado quando o idioma muda.
/// </remarks>
public sealed class SyncModeNameConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture) =>
        values.Length > 0 && values[0] is SyncMode mode ? Loc.SyncModeName(mode) : string.Empty;
    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) => throw new NotImplementedException();
}

public sealed class InverseBoolToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return (bool)value ? Visibility.Collapsed : Visibility.Visible;
    }
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotImplementedException();
}

/// <summary>
/// Espaço entre cartões (double) → margem só à direita e embaixo ("0,0,s,s"), como na grade de álbuns.
/// </summary>
public sealed class SpacingToMarginConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var spacing = value is double d && double.IsFinite(d) && d > 0 ? d : 0;
        return new Thickness(0, 0, spacing, spacing);
    }
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotImplementedException();
}

/// <summary>
/// Converte (timestampMs, totalDurationMs, larguraPx) em coordenada X para Canvas.Left.
/// O cálculo em si fica em <see cref="TANKGManager.Core.Utils.TimelineMath"/>; o parâmetro
/// opcional é um deslocamento em pixels (ex.: "-15" para centralizar um marcador de 30px).
/// </summary>
public sealed class TimelineXConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        if (values.Length < 3) return 0d;

        var ms = ToLong(values[0]);
        var total = ToLong(values[1]);
        var width = values[2] is double w ? w : 0d;

        var offset = 0d;
        if (parameter is string s)
            double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out offset);

        return TANKGManager.Core.Utils.TimelineMath.MsToPixels(ms, total, width) + offset;
    }

    private static long ToLong(object value) => value switch
    {
        long l => l,
        int i => i,
        double d => (long)d,
        _ => 0
    };

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
