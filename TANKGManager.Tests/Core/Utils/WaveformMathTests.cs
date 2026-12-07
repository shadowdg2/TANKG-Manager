using TANKGManager.Core.Utils;

namespace TANKGManager.Tests.Core.Utils;

public class WaveformMathTests
{
    [Fact]
    public void Normalize_ScalesLoudestPeakToOne()
    {
        var result = WaveformMath.Normalize([0.1f, 0.25f, 0.5f]);

        Assert.Equal([0.2f, 0.5f, 1f], result);
    }

    [Fact]
    public void Normalize_UsesAbsoluteValues()
    {
        Assert.Equal([1f, 0.5f], WaveformMath.Normalize([-0.4f, 0.2f]));
    }

    [Fact]
    public void Normalize_KeepsSilenceAsZero()
    {
        Assert.Equal([0f, 0f, 0f], WaveformMath.Normalize([0f, 0f, 0f]));
    }

    [Fact]
    public void ResampleToColumns_TakesMaxOfEachSegment()
    {
        float[] peaks = [0.1f, 0.9f, 0.2f, 0.3f, 0.8f, 0.1f];

        var result = WaveformMath.ResampleToColumns(peaks, 3);

        Assert.Equal([0.9f, 0.3f, 0.8f], result);
    }

    [Fact]
    public void ResampleToColumns_StretchesWhenMoreColumnsThanPeaks()
    {
        var result = WaveformMath.ResampleToColumns([0.2f, 1f], 4);

        Assert.Equal([0.2f, 0.2f, 1f, 1f], result);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void ResampleToColumns_ReturnsEmpty_ForInvalidColumns(int columns)
    {
        Assert.Empty(WaveformMath.ResampleToColumns([0.5f], columns));
    }

    [Fact]
    public void ResampleToColumns_ReturnsEmpty_ForNoPeaks()
    {
        Assert.Empty(WaveformMath.ResampleToColumns([], 100));
    }
}
