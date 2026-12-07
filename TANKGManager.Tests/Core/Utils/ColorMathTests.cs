using TANKGManager.Core.Utils;

namespace TANKGManager.Tests.Core.Utils;

public sealed class ColorMathTests
{
    [Theory]
    [InlineData("#1DB954", 0x1D, 0xB9, 0x54)]
    [InlineData("1db954", 0x1D, 0xB9, 0x54)]
    [InlineData("#F0A", 0xFF, 0x00, 0xAA)]
    [InlineData("  #FFFFFF ", 0xFF, 0xFF, 0xFF)]
    public void TryParseHex_AcceptsCommonFormats(string text, byte r, byte g, byte b)
    {
        Assert.True(ColorMath.TryParseHex(text, out var color));
        Assert.Equal(new RgbColor(r, g, b), color);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("#12345")]
    [InlineData("#GGGGGG")]
    [InlineData("azul")]
    public void TryParseHex_RejectsInvalidText(string? text)
    {
        Assert.False(ColorMath.TryParseHex(text, out _));
    }

    [Fact]
    public void ToHex_FormatsUppercaseWithHash()
    {
        Assert.Equal("#0A0B0C", ColorMath.ToHex(new RgbColor(10, 11, 12)));
    }

    [Theory]
    [InlineData(0, 1, 1, 255, 0, 0)]     // vermelho
    [InlineData(120, 1, 1, 0, 255, 0)]   // verde
    [InlineData(240, 1, 1, 0, 0, 255)]   // azul
    [InlineData(60, 1, 1, 255, 255, 0)]  // amarelo
    [InlineData(0, 0, 1, 255, 255, 255)] // branco
    [InlineData(0, 0, 0, 0, 0, 0)]       // preto
    public void HsvToRgb_ConvertsPrimaryColors(double h, double s, double v, byte r, byte g, byte b)
    {
        Assert.Equal(new RgbColor(r, g, b), ColorMath.HsvToRgb(new HsvColor(h, s, v)));
    }

    [Theory]
    [InlineData("#1DB954")]
    [InlineData("#8B5CF6")]
    [InlineData("#FF7A00")]
    [InlineData("#00BCD4")]
    [InlineData("#808080")]
    public void RgbToHsv_RoundTripsWithoutLoss(string hex)
    {
        ColorMath.TryParseHex(hex, out var original);
        var roundTrip = ColorMath.HsvToRgb(ColorMath.RgbToHsv(original));
        Assert.Equal(original, roundTrip);
    }

    [Theory]
    [InlineData("#1DB954", 0, 0, 0)]       // verde claro → texto preto
    [InlineData("#FFC107", 0, 0, 0)]       // âmbar → texto preto
    [InlineData("#3F00A0", 255, 255, 255)] // roxo escuro → texto branco
    [InlineData("#000000", 255, 255, 255)]
    public void GetContrastingForeground_PicksMostReadableText(string hex, byte r, byte g, byte b)
    {
        ColorMath.TryParseHex(hex, out var background);
        Assert.Equal(new RgbColor(r, g, b), ColorMath.GetContrastingForeground(background));
    }

    [Fact]
    public void Adjust_LightensAndDarkens()
    {
        var gray = new RgbColor(100, 100, 100);
        Assert.Equal(new RgbColor(255, 255, 255), ColorMath.Adjust(gray, 1));
        Assert.Equal(new RgbColor(0, 0, 0), ColorMath.Adjust(gray, -1));
        Assert.Equal(gray, ColorMath.Adjust(gray, 0));
        Assert.True(ColorMath.Adjust(gray, 0.2).R > gray.R);
    }

    [Theory]
    [InlineData(100, 0, 0, 1)]    // direita → 0°
    [InlineData(0, -100, 90, 1)]  // cima (y negativo na tela) → 90°
    [InlineData(-50, 0, 180, 0.5)]
    [InlineData(0, 100, 270, 1)]  // baixo → 270°
    public void PointToHueSaturation_MapsScreenPoints(double dx, double dy, double hue, double saturation)
    {
        var (h, s) = ColorMath.PointToHueSaturation(dx, dy, 100);
        Assert.Equal(hue, h, 6);
        Assert.Equal(saturation, s, 6);
    }

    [Fact]
    public void PointToHueSaturation_ClampsOutsideTheWheel()
    {
        var (_, s) = ColorMath.PointToHueSaturation(500, 0, 100);
        Assert.Equal(1, s);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(45, 0.3)]
    [InlineData(200, 0.75)]
    [InlineData(315, 1)]
    public void HueSaturationToPoint_IsInverseOfPointToHueSaturation(double hue, double saturation)
    {
        var (x, y) = ColorMath.HueSaturationToPoint(hue, saturation, 100);
        var (h, s) = ColorMath.PointToHueSaturation(x, y, 100);
        Assert.Equal(hue, h, 6);
        Assert.Equal(saturation, s, 6);
    }

    [Fact]
    public void Mix_InterpolatesBetweenColors()
    {
        var black = new RgbColor(0, 0, 0);
        var white = new RgbColor(255, 255, 255);
        Assert.Equal(black, ColorMath.Mix(black, white, 0));
        Assert.Equal(white, ColorMath.Mix(black, white, 1));
        Assert.Equal(new RgbColor(128, 128, 128), ColorMath.Mix(black, white, 0.5));
        Assert.Equal(white, ColorMath.Mix(black, white, 7)); // limitado a 1
    }

    [Fact]
    public void Muted_KeepsHueButIsLessSaturatedThanAccent()
    {
        ColorMath.TryParseHex(ColorMath.DefaultAccentHex, out var green);
        var muted = ColorMath.Muted(green);
        Assert.True(muted.G > muted.R && muted.G > muted.B); // continua "verde"
        Assert.True(ColorMath.RgbToHsv(muted).S < ColorMath.RgbToHsv(green).S);
    }
}
