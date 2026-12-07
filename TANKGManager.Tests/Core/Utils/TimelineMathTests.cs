using TANKGManager.Core.Utils;
using Xunit;

namespace TANKGManager.Tests.Core.Utils;

public class TimelineMathTests
{
    [Theory]
    [InlineData(0, 100000, 1000, 0)]
    [InlineData(500, 100000, 1000, 50000)]
    [InlineData(1000, 100000, 1000, 100000)]
    [InlineData(-100, 100000, 1000, 0)]
    [InlineData(1100, 100000, 1000, 100000)]
    [InlineData(333, 100000, 1000, 33300)]
    public void PixelsToMs_ShouldConvertCorrectly(double x, long totalMs, double width, long expectedMs)
    {
        Assert.Equal(expectedMs, TimelineMath.PixelsToMs(x, totalMs, width));
    }

    [Theory]
    [InlineData(0, 100000, 1000, 0)]
    [InlineData(50000, 100000, 1000, 500)]
    [InlineData(100000, 100000, 1000, 1000)]
    [InlineData(-5000, 100000, 1000, 0)]
    [InlineData(105000, 100000, 1000, 1000)]
    public void MsToPixels_ShouldConvertCorrectly(long ms, long totalMs, double width, double expectedPixels)
    {
        Assert.Equal(expectedPixels, TimelineMath.MsToPixels(ms, totalMs, width), 2);
    }

    [Theory]
    [InlineData(100000, 0)]      // largura zero
    [InlineData(100000, -50)]    // largura negativa
    [InlineData(0, 1000)]        // duração zero
    [InlineData(-1, 1000)]       // duração negativa (não pode lançar exceção)
    public void Conversions_ReturnZero_WhenWidthOrDurationInvalid(long totalMs, double width)
    {
        Assert.Equal(0, TimelineMath.PixelsToMs(500, totalMs, width));
        Assert.Equal(0, TimelineMath.MsToPixels(500, totalMs, width));
    }

    [Fact]
    public void PixelsToMs_ReturnsZero_WhenXIsNaN()
    {
        Assert.Equal(0, TimelineMath.PixelsToMs(double.NaN, 100000, 1000));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(12345)]
    [InlineData(99999)]
    [InlineData(100000)]
    public void RoundTrip_MsToPixelsToMs_IsStable(long ms)
    {
        const long total = 100000;
        const double width = 1000;
        var x = TimelineMath.MsToPixels(ms, total, width);
        Assert.Equal(ms, TimelineMath.PixelsToMs(x, total, width));
    }

    [Theory]
    [InlineData(-10, 1000, 0)]
    [InlineData(500, 1000, 500)]
    [InlineData(5000, 1000, 1000)]
    [InlineData(5000, 0, 5000)]   // duração desconhecida: apenas não-negativo
    [InlineData(-5, 0, 0)]
    public void ClampTimestamp_LimitsToValidRange(long ms, long total, long expected)
    {
        Assert.Equal(expected, TimelineMath.ClampTimestamp(ms, total));
    }

    [Theory]
    [InlineData(180000, 1000, 70, 15000)]   // 3 min em 1000px → 15s (≈83px) é o menor ≥ 70px
    [InlineData(60000, 1200, 70, 5000)]     // 1 min em 1200px → 5s = 100px
    [InlineData(600000, 800, 70, 60000)]
    public void GetTickIntervalMs_PicksSmallestReadableInterval(long total, double width, double minPx, long expected)
    {
        Assert.Equal(expected, TimelineMath.GetTickIntervalMs(total, width, minPx));
    }

    [Theory]
    [InlineData(0, 1000)]
    [InlineData(1000, 0)]
    public void GetTickIntervalMs_ReturnsZero_WhenInvalid(long total, double width)
    {
        Assert.Equal(0, TimelineMath.GetTickIntervalMs(total, width));
    }

    [Theory]
    [InlineData(0, "00:00.000")]
    [InlineData(75250, "01:15.250")]
    [InlineData(600001, "10:00.001")]
    [InlineData(-5, "00:00.000")]
    public void FormatTimestamp_UsesMinutesSecondsMillis(long ms, string expected)
    {
        Assert.Equal(expected, TimelineMath.FormatTimestamp(ms));
    }

    [Theory]
    [InlineData("01:15.250", 75250)]
    [InlineData("1:15.25", 75250)]
    [InlineData("1:15.5", 75500)]
    [InlineData("01:15", 75000)]
    [InlineData("01:15,250", 75250)]
    [InlineData("75250", 75250)]
    [InlineData("  0  ", 0)]
    [InlineData("12:00.000", 720000)]
    public void TryParseTimestamp_AcceptsValidFormats(string text, long expected)
    {
        Assert.True(TimelineMath.TryParseTimestamp(text, out var ms));
        Assert.Equal(expected, ms);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("-100")]
    [InlineData("01:75")]       // segundos > 59
    [InlineData("01:15.2500")]  // mais de 3 casas
    [InlineData("1:2:3")]
    [InlineData("01:15.")]
    public void TryParseTimestamp_RejectsInvalidInput(string? text)
    {
        Assert.False(TimelineMath.TryParseTimestamp(text, out _));
    }

    [Theory]
    [InlineData(1, 1, "1A")]
    [InlineData(4, 2, "4B")]
    [InlineData(9, 4, "9D")]
    [InlineData(null, null, "?")]
    public void FormatPresetCode_ReturnsBankAndLetter(int? bank, int? position, string expected)
    {
        Assert.Equal(expected, TimelineMath.FormatPresetCode(bank, position));
    }

    [Theory]
    [InlineData(0, "0:00")]
    [InlineData(75000, "1:15")]
    [InlineData(605000, "10:05")]
    public void FormatRulerLabel_IsCompact(long ms, string expected)
    {
        Assert.Equal(expected, TimelineMath.FormatRulerLabel(ms));
    }
}
