using System.Globalization;
using System.Windows;
using System.Windows.Data;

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

public sealed class InverseBoolToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return (bool)value ? Visibility.Collapsed : Visibility.Visible;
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
