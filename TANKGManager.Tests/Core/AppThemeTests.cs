using TANKGManager.Core.Models;
using TANKGManager.Core.Utils;

namespace TANKGManager.Tests.Core;

/// <summary>Etapa 8F: escolha do tema efetivo e tom apagado da cor de destaque.</summary>
public sealed class AppThemeTests
{
    [Theory]
    [InlineData(AppTheme.Dark, false, false)]
    [InlineData(AppTheme.Dark, true, false)]
    [InlineData(AppTheme.Light, false, true)]
    [InlineData(AppTheme.Light, true, true)]
    [InlineData(AppTheme.System, false, false)]
    [InlineData(AppTheme.System, true, true)]
    [InlineData((AppTheme)9, true, false)]
    public void IsLight_FollowsTheChoiceOrWindows(AppTheme theme, bool systemLight, bool expected)
    {
        Assert.Equal(expected, AppThemes.IsLight(theme, systemLight));
    }

    [Fact]
    public void Muted_DarkThemeKeepsTheOriginalTone()
    {
        var accent = new RgbColor(0x1D, 0xB9, 0x54);
        Assert.Equal(ColorMath.Muted(accent), ColorMath.Muted(accent, lightTheme: false));
    }

    [Fact]
    public void Muted_LightThemeIsLighterThanOnDark()
    {
        var accent = new RgbColor(0x1D, 0xB9, 0x54);
        static int Sum(RgbColor c) => c.R + c.G + c.B;

        Assert.True(Sum(ColorMath.Muted(accent, lightTheme: true)) > Sum(ColorMath.Muted(accent, lightTheme: false)));
    }
}
