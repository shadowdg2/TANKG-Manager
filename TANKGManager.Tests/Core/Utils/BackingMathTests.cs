using TANKGManager.Core.Models;
using TANKGManager.Core.Utils;

namespace TANKGManager.Tests.Core.Utils;

public sealed class BackingMathTests
{
    [Theory]
    [InlineData(10_000, 0, 10_000)]
    [InlineData(10_000, 1_500, 11_500)]   // backing com introdução maior: pula 1,5 s dela
    [InlineData(10_000, -1_500, 8_500)]   // backing começa depois
    [InlineData(0, -1_500, -1_500)]       // antes de a backing começar
    public void BackingTimeMs_IsOriginalPlusOffset(long original, long offset, long expected) =>
        Assert.Equal(expected, BackingMath.BackingTimeMs(original, offset));

    [Theory]
    [InlineData(1_000, 44_100, 44_100)]
    [InlineData(10, 44_100, 441)]
    [InlineData(-10, 48_000, -480)]
    [InlineData(1, 44_100, 44)]           // 44,1 → 44
    public void MsToFrames_Rounds(long ms, int rate, long expected) =>
        Assert.Equal(expected, BackingMath.MsToFrames(ms, rate));

    [Fact]
    public void FramesToMs_IsInverseForWholeMilliseconds()
    {
        foreach (var ms in new long[] { 0, 10, 100, 1_000, -2_340, 600_000 })
            Assert.Equal(ms, BackingMath.FramesToMs(BackingMath.MsToFrames(ms, 48_000), 48_000));

        Assert.Throws<ArgumentOutOfRangeException>(() => BackingMath.MsToFrames(1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => BackingMath.FramesToMs(1, -1));
    }

    [Theory]
    [InlineData(0, 500, 500)]
    [InlineData(100, -500, 0)]   // ainda no silêncio inicial: leitor espera no começo
    [InlineData(800, -500, 300)]
    public void BackingStartFrame_NeverNegative(long timeline, long offset, long expected) =>
        Assert.Equal(expected, BackingMath.BackingStartFrame(timeline, offset));

    [Fact]
    public void PlanRead_PositiveOffset_ReadsEverythingFromBacking()
    {
        var plan = BackingMath.PlanRead(timelineFrame: 0, offsetFrames: 400, timelineLengthFrames: 10_000, requestedFrames: 512);
        Assert.Equal(new BackingReadPlan(0, 512), plan);
        Assert.Equal(512, plan.TotalFrames);
    }

    [Fact]
    public void PlanRead_NegativeOffset_SilenceThenBacking()
    {
        // Backing entra no quadro 300 da linha do tempo; bloco começa em 0.
        Assert.Equal(new BackingReadPlan(300, 212), BackingMath.PlanRead(0, -300, 10_000, 512));

        // Bloco inteiro dentro do silêncio.
        Assert.Equal(new BackingReadPlan(512, 0), BackingMath.PlanRead(0, -5_000, 10_000, 512));

        // Já passou do silêncio.
        Assert.Equal(new BackingReadPlan(0, 512), BackingMath.PlanRead(1_000, -300, 10_000, 512));
    }

    [Fact]
    public void PlanRead_StopsAtEndOfOriginal_EvenIfBackingIsLonger()
    {
        Assert.Equal(new BackingReadPlan(0, 100), BackingMath.PlanRead(9_900, 0, 10_000, 512));
        Assert.Equal(new BackingReadPlan(0, 0), BackingMath.PlanRead(10_000, 0, 10_000, 512));
        Assert.Equal(new BackingReadPlan(0, 0), BackingMath.PlanRead(12_000, 0, 10_000, 512));

        // Original curtíssima, toda dentro do silêncio inicial.
        Assert.Equal(new BackingReadPlan(50, 0), BackingMath.PlanRead(0, -1_000, 50, 512));
    }

    [Fact]
    public void PlanRead_RejectsNegativeRequest() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => BackingMath.PlanRead(0, 0, 100, -1));

    [Fact]
    public void ChannelGains_FollowTheOriginalBackingSwitch()
    {
        Assert.Equal((0f, 0.4f), BackingMath.ChannelGains(0.8f, 0.5f, AudioSourceMode.Backing, listenToBoth: false));
        Assert.Equal((0.8f, 0f), BackingMath.ChannelGains(0.8f, 0.5f, AudioSourceMode.Original, listenToBoth: false));

        // Conferir alinhamento: os dois ao mesmo tempo, independente da chave.
        Assert.Equal((0.8f, 0.4f), BackingMath.ChannelGains(0.8f, 0.5f, AudioSourceMode.Original, listenToBoth: true));
        Assert.Equal((0.8f, 0.4f), BackingMath.ChannelGains(0.8f, 0.5f, AudioSourceMode.Backing, listenToBoth: true));

        // Reforço da backing (até 150%).
        Assert.Equal((0f, 1.2f), BackingMath.ChannelGains(0.8f, 1.5f, AudioSourceMode.Backing, false));

        // Valores fora da faixa são limitados.
        Assert.Equal((0f, 1.5f), BackingMath.ChannelGains(2f, 3f, AudioSourceMode.Backing, false));
    }
}
