using TANKGManager.Core.Utils;

namespace TANKGManager.Tests.Core.Utils;

public sealed class VolumeMathTests
{
    [Theory]
    [InlineData(0.0, 0.0)]
    [InlineData(-0.5, 0.0)]
    [InlineData(1.0, 1.0)]
    [InlineData(1.5, 1.0)]
    [InlineData(double.NaN, 0.0)]
    public void PositionToGain_HandlesLimits(double position, float expected)
    {
        Assert.Equal(expected, VolumeMath.PositionToGain(position));
    }

    [Theory]
    [InlineData(0.8, -10)]  // cada 20% da barra = 10 dB (≈ "metade do volume percebido")
    [InlineData(0.6, -20)]
    [InlineData(0.4, -30)]
    [InlineData(0.2, -40)]
    public void PositionToGain_IsLinearInDecibels(double position, double expectedDb)
    {
        Assert.Equal(expectedDb, VolumeMath.GainToDb(VolumeMath.PositionToGain(position)), 3);
    }

    [Fact]
    public void PositionToGain_EqualStepsGiveEqualRatios()
    {
        // Em escala perceptual, subir 10% da barra multiplica o ganho sempre pelo mesmo fator,
        // não importa se é de 40→50% ou de 80→90%.
        var lowRatio = VolumeMath.PositionToGain(0.5) / VolumeMath.PositionToGain(0.4);
        var highRatio = VolumeMath.PositionToGain(0.9) / VolumeMath.PositionToGain(0.8);
        Assert.Equal(lowRatio, highRatio, 3);
    }

    [Fact]
    public void PositionToGain_IsStrictlyIncreasing()
    {
        var previous = -1f;
        for (var i = 0; i <= 1000; i++)
        {
            var gain = VolumeMath.PositionToGain(i / 1000.0);
            Assert.True(gain > previous, $"não cresce em {i / 10.0}%");
            previous = gain;
        }
    }

    [Theory]
    [InlineData(0.01)]
    [InlineData(0.049)]
    [InlineData(0.05)]
    [InlineData(0.37)]
    [InlineData(0.75)]
    [InlineData(0.999)]
    public void GainToPosition_IsInverseOfPositionToGain(double position)
    {
        Assert.Equal(position, VolumeMath.GainToPosition(VolumeMath.PositionToGain(position)), 4);
    }

    [Fact]
    public void GainToPosition_HandlesLimits()
    {
        Assert.Equal(0, VolumeMath.GainToPosition(0f));
        Assert.Equal(0, VolumeMath.GainToPosition(-1f));
        Assert.Equal(1, VolumeMath.GainToPosition(1f));
        Assert.Equal(1, VolumeMath.GainToPosition(2f));
    }
}
