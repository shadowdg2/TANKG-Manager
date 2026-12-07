using NAudio.Wave;

namespace TANKGManager.Infrastructure.Audio;

/// <summary>
/// Percorre um fluxo de amostras e guarda o pico absoluto de cada "balde" (bucket) de tempo.
/// Todos os canais são combinados (o maior valor entre L e R).
/// Separado do serviço para ser testável com fontes de áudio sintéticas.
/// </summary>
public static class WaveformPeakCalculator
{
    private const int FramesPerRead = 8192;

    /// <param name="source">Fonte de amostras float (ex.: AudioFileReader).</param>
    /// <param name="totalFrames">Total de frames (amostras por canal) da fonte.</param>
    /// <param name="bucketCount">Quantidade de picos desejada.</param>
    public static float[] Compute(ISampleProvider source, long totalFrames, int bucketCount, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (bucketCount <= 0 || totalFrames <= 0)
            return [];

        var channels = Math.Max(1, source.WaveFormat.Channels);
        var framesPerBucket = Math.Max(1L, (long)Math.Ceiling(totalFrames / (double)bucketCount));
        var peaks = new float[bucketCount];
        var buffer = new float[FramesPerRead * channels];

        long frameIndex = 0;
        int read;
        while ((read = source.Read(buffer.AsSpan())) > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();

            for (var i = 0; i < read; i += channels)
            {
                var bucket = (int)Math.Min(frameIndex / framesPerBucket, bucketCount - 1);
                var limit = Math.Min(i + channels, read);
                for (var ch = i; ch < limit; ch++)
                {
                    var value = Math.Abs(buffer[ch]);
                    if (value > peaks[bucket]) peaks[bucket] = value;
                }
                frameIndex++;
            }
        }

        return peaks;
    }
}
