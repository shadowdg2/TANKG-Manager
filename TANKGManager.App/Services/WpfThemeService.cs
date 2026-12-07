using System.Windows;
using System.Windows.Media;
using TANKGManager.Core.Services;
using TANKGManager.Core.Utils;

namespace TANKGManager.App.Services;

/// <summary>
/// Aplica a cor de destaque no app inteiro trocando os pincéis globais de Application.Resources.
/// Como a interface usa {DynamicResource AccentBrush}, todos os elementos se atualizam na hora.
/// Os cálculos (variação de hover e cor do texto com contraste) ficam no <see cref="ColorMath"/> (Core).
/// </summary>
public sealed class WpfThemeService : IThemeService
{
    public void ApplyAccentColor(string hex)
    {
        if (!ColorMath.TryParseHex(hex, out var accent)) return;

        var resources = Application.Current.Resources;
        var accentBrush = CreateBrush(accent);

        resources["AccentBrush"] = accentBrush;
        resources["AccentHoverBrush"] = CreateBrush(ColorMath.Adjust(accent, 0.12));
        resources["AccentForegroundBrush"] = CreateBrush(ColorMath.GetContrastingForeground(accent));
        resources["AccentMutedBrush"] = CreateBrush(ColorMath.Muted(accent));
        resources["InputFocusBorderBrush"] = accentBrush;
    }

    private static SolidColorBrush CreateBrush(RgbColor color)
    {
        var brush = new SolidColorBrush(Color.FromRgb(color.R, color.G, color.B));
        brush.Freeze(); // pincel imutável: mais leve e seguro para compartilhar
        return brush;
    }
}
