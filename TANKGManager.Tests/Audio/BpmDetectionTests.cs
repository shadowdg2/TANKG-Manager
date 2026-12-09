using TANKGManager.Infrastructure.Audio;

namespace TANKGManager.Tests.Audio;

/// <summary>Etapa 8B: detector de BPM com sinais sintéticos de andamento conhecido.</summary>
public sealed class BpmDetectionTests
{
    private const int Rate = 8000;

    /// <summary>Pulsos de ruído com decaimento rápido a cada batida (como um bumbo), sobre um ruído de fundo.</summary>
    private static float[] Pulses(double bpm, double seconds, int seed = 7, bool accentEveryOther = false, bool eighths = false)
    {
        var random = new Random(seed);
        var samples = new float[(int)(seconds * Rate)];
        for (var i = 0; i < samples.Length; i++) samples[i] = (float)((random.NextDouble() - 0.5) * 0.01);

        var beatSamples = Rate * 60.0 / bpm;
        var step = eighths ? beatSamples / 2 : beatSamples;
        var index = 0;
        for (var t = 0.0; t < samples.Length; t += step, index++)
        {
            var level = eighths && index % 2 == 1 ? 0.35 : (accentEveryOther && index % 2 == 1 ? 0.6 : 1.0);
            var start = (int)Math.Round(t);
            for (var k = 0; k < Rate / 25 && start + k < samples.Length; k++)
                samples[start + k] += (float)(level * Math.Exp(-k / (Rate * 0.01)) * (random.NextDouble() - 0.5));
        }
        return samples;
    }

    private static double? Detect(float[] samples) =>
        BpmDetectionService.AnalyzeEnergy(BackingAlignmentService.ComputeEnergy(samples, Rate))?.Bpm;

    [Theory]
    [InlineData(80)]
    [InlineData(95)]
    [InlineData(120)]
    [InlineData(128.5)]
    [InlineData(140)]
    [InlineData(160)]
    public void DetectsKnownTempo(double bpm)
    {
        var detected = Detect(Pulses(bpm, 40));

        Assert.NotNull(detected);
        Assert.InRange(detected!.Value, bpm - 0.5, bpm + 0.5);
    }

    [Fact]
    public void EighthNoteHiHats_DoNotDoubleTheTempo()
    {
        var detected = Detect(Pulses(100, 40, eighths: true));

        Assert.NotNull(detected);
        Assert.InRange(detected!.Value, 99.5, 100.5);
    }

    [Fact]
    public void ClearPulse_HasHighConfidence()
    {
        var result = BpmDetectionService.AnalyzeEnergy(BackingAlignmentService.ComputeEnergy(Pulses(120, 40), Rate));

        Assert.NotNull(result);
        Assert.True(result!.IsReliable, $"confiança {result.Confidence}");
    }

    [Fact]
    public void TooShort_ReturnsNull()
    {
        Assert.Null(Detect(Pulses(120, 5)));
    }
}
