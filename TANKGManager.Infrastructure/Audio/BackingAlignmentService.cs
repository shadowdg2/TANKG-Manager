using NAudio.Dsp;
using NAudio.Wave;
using TANKGManager.Core.Localization;
using TANKGManager.Core.Models;
using TANKGManager.Core.Services;

namespace TANKGManager.Infrastructure.Audio;

/// <summary>
/// Alinhamento automático da backing (etapa 7E), sem pacote novo:
/// 1. os dois arquivos viram mono e um "envelope de energia" de 1 ms (funciona com qualquer taxa
///    de amostragem, sem reamostrar);
/// 2. desse envelope sai o "envelope de ataques" (onde o som cresce de repente: bateria e baixo,
///    que existem nos dois arquivos; a guitarra que falta na backing pesa pouco);
/// 3. correlação cruzada via FFT do NAudio, em 10 ms, numa janela de ±30 s;
/// 4. refinamento em 1 ms perto do pico;
/// 5. o mesmo em trechos do começo, do meio e do fim, para detectar deriva.
/// </summary>
public sealed class BackingAlignmentService : IBackingAlignmentService
{
    /// <summary>Envelope fino: 1 quadro = 1 ms.</summary>
    public const int FineRateHz = 1000;

    /// <summary>Envelope da busca: 10 quadros finos = 10 ms.</summary>
    public const int CoarseFactor = 10;

    public const long SearchWindowMs = 30_000;
    public const long SegmentLengthMs = 30_000;
    public const long SegmentSearchMs = 10_000;
    private const int FineRefineMs = 30;

    /// <summary>Picos a menos de 250 ms do melhor não contam como "concorrentes".</summary>
    private const int PeakExclusionCoarse = 25;

    public Task<BackingAlignmentResult> AnalyzeAsync(
        string originalPath,
        string backingPath,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(originalPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(backingPath);

        return Task.Run(() =>
        {
            var original = ReadEnergy(originalPath, p => progress?.Report(p * 0.45), cancellationToken);
            var backing = ReadEnergy(backingPath, p => progress?.Report(0.45 + p * 0.45), cancellationToken);
            var result = AnalyzeEnergies(original, backing, cancellationToken);
            progress?.Report(1);
            return result;
        }, cancellationToken);
    }

    #region Leitura

    /// <summary>Lê o arquivo inteiro e devolve a energia média de cada 1 ms (mono).</summary>
    public static float[] ReadEnergy(string path, Action<double>? onProgress, CancellationToken cancellationToken)
    {
        try
        {
            using var reader = new AudioFileReader(path);
            var channels = Math.Max(1, reader.WaveFormat.Channels);
            var accumulator = new EnergyAccumulator(reader.WaveFormat.SampleRate, FineRateHz);
            var buffer = new float[reader.WaveFormat.SampleRate * channels]; // ~1 s por leitura
            var total = reader.Length;
            int read;
            ISampleProvider samples = reader;
            while ((read = samples.Read(buffer.AsSpan())) > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                for (var i = 0; i + channels <= read; i += channels)
                {
                    float sum = 0;
                    for (var c = 0; c < channels; c++) sum += buffer[i + c];
                    accumulator.Add(sum / channels);
                }
                onProgress?.Invoke(total > 0 ? Math.Min(1, (double)reader.Position / total) : 0);
            }
            return accumulator.Finish();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new InvalidOperationException(Loc.T("Err_AlignRead", Path.GetFileName(path)), ex);
        }
    }

    /// <summary>Energia média por quadro de amostras mono já em memória (usado pelos testes).</summary>
    public static float[] ComputeEnergy(float[] mono, int sampleRate, int frameRateHz = FineRateHz)
    {
        ArgumentNullException.ThrowIfNull(mono);
        var accumulator = new EnergyAccumulator(sampleRate, frameRateHz);
        foreach (var s in mono) accumulator.Add(s);
        return accumulator.Finish();
    }

    /// <summary>Atalho para os testes: amostras mono → resultado.</summary>
    public static BackingAlignmentResult AnalyzeSamples(float[] originalMono, int originalRate, float[] backingMono, int backingRate) =>
        AnalyzeEnergies(ComputeEnergy(originalMono, originalRate), ComputeEnergy(backingMono, backingRate), CancellationToken.None);

    private sealed class EnergyAccumulator(int sampleRate, int frameRateHz)
    {
        private readonly double _samplesPerFrame = (double)sampleRate / frameRateHz;
        private readonly List<float> _frames = [];
        private long _sampleIndex;
        private double _sum;
        private int _count;

        public void Add(float sample)
        {
            _sum += sample * sample;
            _count++;
            _sampleIndex++;
            if (_sampleIndex >= (_frames.Count + 1) * _samplesPerFrame)
            {
                _frames.Add((float)(_sum / _count));
                _sum = 0;
                _count = 0;
            }
        }

        public float[] Finish()
        {
            if (_count > 0) _frames.Add((float)(_sum / _count));
            return _frames.ToArray();
        }
    }

    #endregion

    #region Análise

    /// <summary>Envelopes de energia de 1 ms → offset, confiança e trechos.</summary>
    public static BackingAlignmentResult AnalyzeEnergies(float[] originalEnergy, float[] backingEnergy, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(originalEnergy);
        ArgumentNullException.ThrowIfNull(backingEnergy);
        if (originalEnergy.Length < 2 * FineRateHz || backingEnergy.Length < 2 * FineRateHz)
            return new BackingAlignmentResult(0, 0, []);

        var aCoarse = Onset(Downsample(originalEnergy, CoarseFactor));
        var bCoarse = Onset(Downsample(backingEnergy, CoarseFactor));
        var aFine = Smooth(Onset(originalEnergy), 5);
        var bFine = Smooth(Onset(backingEnergy), 5);
        cancellationToken.ThrowIfCancellationRequested();

        // Música inteira: correlação via FFT na janela de busca.
        var maxLag = (int)(SearchWindowMs / CoarseFactor);
        var corr = CrossCorrelateFft(aCoarse, bCoarse, maxLag);
        var (bestIndex, confidence) = PickPeak(corr);
        var coarseLagMs = (long)(bestIndex - maxLag) * CoarseFactor;
        var offsetMs = RefineFine(aFine, bFine, coarseLagMs, 0, aFine.Length);
        cancellationToken.ThrowIfCancellationRequested();

        // Trechos do começo, meio e fim (músicas de pelo menos 90 s).
        var segments = new List<AlignmentSegment>();
        var lengthMs = (long)originalEnergy.Length;
        if (lengthMs >= 3 * SegmentLengthMs)
        {
            foreach (var fraction in new[] { 0.15, 0.5, 0.85 })
            {
                cancellationToken.ThrowIfCancellationRequested();
                var centerMs = (long)(lengthMs * fraction);
                var startMs = Math.Clamp(centerMs - SegmentLengthMs / 2, 0, lengthMs - SegmentLengthMs);
                segments.Add(MeasureSegment(aCoarse, bCoarse, aFine, bFine, startMs, offsetMs));
            }
        }

        return new BackingAlignmentResult(offsetMs, confidence, segments);
    }

    private static AlignmentSegment MeasureSegment(float[] aCoarse, float[] bCoarse, float[] aFine, float[] bFine, long startMs, long globalOffsetMs)
    {
        var start = (int)(startMs / CoarseFactor);
        var length = (int)(SegmentLengthMs / CoarseFactor);
        var center = (int)(globalOffsetMs / CoarseFactor);
        var range = (int)(SegmentSearchMs / CoarseFactor);

        var corr = new double[2 * range + 1];
        for (var k = 0; k < corr.Length; k++)
            corr[k] = Dot(aCoarse, bCoarse, start, length, center - range + k);

        var (bestIndex, confidence) = PickPeak(corr);
        var lagMs = (long)(center - range + bestIndex) * CoarseFactor;
        var offset = RefineFine(aFine, bFine, lagMs, (int)startMs, (int)SegmentLengthMs);
        return new AlignmentSegment(startMs + SegmentLengthMs / 2, offset, confidence);
    }

    /// <summary>
    /// Melhor pico e confiança (0..1). A confiança mede quanto o pico se destaca do "ruído" da
    /// correlação (z-score) e do segundo melhor pico; batidas repetidas geram picos parecidos e baixam a nota.
    /// </summary>
    public static (int Index, double Confidence) PickPeak(IReadOnlyList<double> corr)
    {
        var best = 0;
        for (var i = 1; i < corr.Count; i++)
            if (corr[i] > corr[best]) best = i;

        var peak = corr[best];
        if (peak <= 0 || corr.Count < 3)
            return (best, 0);

        double mean = 0;
        foreach (var v in corr) mean += v;
        mean /= corr.Count;
        double variance = 0;
        foreach (var v in corr) variance += (v - mean) * (v - mean);
        var std = Math.Sqrt(variance / corr.Count);

        var second = double.MinValue;
        for (var i = 0; i < corr.Count; i++)
            if (Math.Abs(i - best) > PeakExclusionCoarse && corr[i] > second) second = corr[i];

        var z = std > 0 ? (peak - mean) / std : 0;
        var prominence = second > double.MinValue ? Math.Clamp((peak - second) / (peak - mean), 0, 1) : 1;

        // z ≈ 4 é o que o acaso produz; z ≥ 12 é um pico inconfundível.
        var zScore = Math.Clamp((z - 4) / 8, 0, 1);
        return (best, Math.Round(Math.Sqrt(zScore * Math.Min(1, prominence * 3)), 3));
    }

    /// <summary>Correlação a[i]·b[i+lag] para lag em [-maxLag, maxLag], via FFT (NAudio).</summary>
    public static double[] CrossCorrelateFft(float[] a, float[] b, int maxLag)
    {
        var n = 1;
        var m = 0;
        while (n < a.Length + b.Length) { n <<= 1; m++; }

        var fa = new Complex[n];
        var fb = new Complex[n];
        for (var i = 0; i < a.Length; i++) fa[i].X = a[i];
        for (var i = 0; i < b.Length; i++) fb[i].X = b[i];
        FastFourierTransform.FFT(true, m, fa);
        FastFourierTransform.FFT(true, m, fb);

        var fc = new Complex[n];
        for (var k = 0; k < n; k++)
        {
            // conj(A)·B → correlação a[i]·b[i+lag]
            fc[k].X = fa[k].X * fb[k].X + fa[k].Y * fb[k].Y;
            fc[k].Y = fa[k].X * fb[k].Y - fa[k].Y * fb[k].X;
        }
        FastFourierTransform.FFT(false, m, fc);

        // A FFT direta do NAudio já divide por n; a inversa não. O produto das duas diretas fica
        // dividido por n² e a inversa multiplica por n: multiplicar por n devolve a soma real.
        var result = new double[2 * maxLag + 1];
        for (var lag = -maxLag; lag <= maxLag; lag++)
            result[lag + maxLag] = (double)fc[((lag % n) + n) % n].X * n;
        return result;
    }

    /// <summary>Refina em 1 ms perto do lag grosso, com interpolação parabólica no pico.</summary>
    private static long RefineFine(float[] aFine, float[] bFine, long coarseLagMs, int start, int length)
    {
        var count = 2 * FineRefineMs + 1;
        var values = new double[count];
        for (var k = 0; k < count; k++)
            values[k] = Dot(aFine, bFine, start, length, (int)coarseLagMs - FineRefineMs + k);

        var best = 0;
        for (var k = 1; k < count; k++)
            if (values[k] > values[best]) best = k;

        double delta = 0;
        if (best > 0 && best < count - 1)
        {
            var y0 = values[best - 1];
            var y1 = values[best];
            var y2 = values[best + 1];
            var denominator = y0 - 2 * y1 + y2;
            if (denominator < 0) delta = Math.Clamp(0.5 * (y0 - y2) / denominator, -0.5, 0.5);
        }

        return (long)Math.Round(coarseLagMs - FineRefineMs + best + delta);
    }

    /// <summary>Σ a[i]·b[i+lag] para i em [start, start+length), só onde os dois existem.</summary>
    private static double Dot(float[] a, float[] b, int start, int length, int lag)
    {
        var from = Math.Max(start, -lag);
        var to = Math.Min(Math.Min(a.Length, start + length), b.Length - lag);
        double sum = 0;
        for (var i = from; i < to; i++) sum += a[i] * b[i + lag];
        return sum;
    }

    /// <summary>
    /// Envelope de ataques: aumento do log da energia de um quadro para o seguinte (só subidas),
    /// normalizado (média 0, desvio 1).
    /// </summary>
    public static float[] Onset(float[] energy)
    {
        var result = new float[energy.Length];
        var previous = Math.Log10(energy.Length > 0 ? energy[0] + 1e-10 : 1e-10);
        for (var i = 1; i < energy.Length; i++)
        {
            var current = Math.Log10(energy[i] + 1e-10);
            result[i] = (float)Math.Max(0, current - previous);
            previous = current;
        }

        double mean = 0;
        foreach (var v in result) mean += v;
        mean /= Math.Max(1, result.Length);
        double variance = 0;
        foreach (var v in result) variance += (v - mean) * (v - mean);
        var std = Math.Sqrt(variance / Math.Max(1, result.Length));
        for (var i = 0; i < result.Length; i++)
            result[i] = std > 0 ? (float)((result[i] - mean) / std) : 0;
        return result;
    }

    private static float[] Downsample(float[] values, int factor)
    {
        var result = new float[values.Length / factor];
        for (var i = 0; i < result.Length; i++)
        {
            float sum = 0;
            for (var k = 0; k < factor; k++) sum += values[i * factor + k];
            result[i] = sum / factor;
        }
        return result;
    }

    private static float[] Smooth(float[] values, int width)
    {
        var result = new float[values.Length];
        var half = width / 2;
        double sum = 0;
        var count = 0;
        for (var i = 0; i < values.Length + half; i++)
        {
            if (i < values.Length) { sum += values[i]; count++; }
            if (i - width >= 0) { sum -= values[i - width]; count--; }
            var target = i - half;
            if (target >= 0 && target < values.Length) result[target] = (float)(sum / count);
        }
        return result;
    }

    #endregion
}
