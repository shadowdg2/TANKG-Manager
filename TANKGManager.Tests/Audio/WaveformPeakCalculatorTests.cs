using NAudio.Wave;
using TANKGManager.Infrastructure.Audio;

namespace TANKGManager.Tests.Audio;

public sealed class WaveformPeakCalculatorTests
{
    /// <summary>Fonte sintética: devolve as amostras fornecidas em blocos.</summary>
    private sealed class ArraySampleProvider(float[] samples, int channels) : ISampleProvider
    {
        private int _position;
        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(8000, channels);

        public int Read(Span<float> buffer)
        {
            var count = Math.Min(buffer.Length, samples.Length - _position);
            samples.AsSpan(_position, count).CopyTo(buffer);
            _position += count;
            return count;
        }
    }

    [Fact]
    public void Compute_ReturnsAbsolutePeakPerBucket()
    {
        // 8 frames mono → 4 baldes de 2 frames
        float[] samples = [0.1f, -0.5f, 0.2f, 0.3f, -0.9f, 0.0f, 0.4f, -0.4f];

        var peaks = WaveformPeakCalculator.Compute(new ArraySampleProvider(samples, 1), totalFrames: 8, bucketCount: 4);

        Assert.Equal([0.5f, 0.3f, 0.9f, 0.4f], peaks);
    }

    [Fact]
    public void Compute_CombinesChannels_UsingLoudest()
    {
        // Estéreo intercalado (L,R): 4 frames → 2 baldes
        float[] samples = [0.1f, 0.7f, 0.2f, 0.1f, -0.6f, 0.1f, 0.1f, 0.2f];

        var peaks = WaveformPeakCalculator.Compute(new ArraySampleProvider(samples, 2), totalFrames: 4, bucketCount: 2);

        Assert.Equal([0.7f, 0.6f], peaks);
    }

    [Fact]
    public void Compute_HandlesSourceLargerThanReadBuffer()
    {
        var samples = new float[50_000];
        samples[^1] = 1f; // pico só no final

        var peaks = WaveformPeakCalculator.Compute(new ArraySampleProvider(samples, 1), samples.Length, bucketCount: 10);

        Assert.Equal(10, peaks.Length);
        Assert.Equal(1f, peaks[^1]);
        Assert.All(peaks[..^1], p => Assert.Equal(0f, p));
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(10, 0)]
    public void Compute_ReturnsEmpty_ForInvalidSizes(long totalFrames, int buckets)
    {
        Assert.Empty(WaveformPeakCalculator.Compute(new ArraySampleProvider([0.5f], 1), totalFrames, buckets));
    }

    [Fact]
    public void Compute_HonorsCancellation()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.Throws<OperationCanceledException>(() =>
            WaveformPeakCalculator.Compute(new ArraySampleProvider(new float[100], 1), 100, 10, cts.Token));
    }
}
