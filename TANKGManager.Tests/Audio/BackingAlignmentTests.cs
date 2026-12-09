using NAudio.Wave;
using TANKGManager.Core.Models;
using TANKGManager.Infrastructure.Audio;

namespace TANKGManager.Tests.Audio;

/// <summary>
/// Alinhamento automático (7E) com sinais sintéticos de offset conhecido: "bateria" (rajadas de ruído
/// em tempos aleatórios) nos dois arquivos e uma "guitarra" (tons sustentados) só na original.
/// </summary>
public sealed class BackingAlignmentTests
{
    /// <summary>
    /// Gera uma música: as batidas acontecem nos tempos musicais sorteados com <paramref name="songSeed"/>;
    /// <paramref name="fileTime"/> diz em que ponto do arquivo cada tempo musical cai (offset, trecho repetido...).
    /// </summary>
    private static float[] Song(int rate, double seconds, int songSeed, int noiseSeed, bool withGuitar, Func<double, double> fileTime)
    {
        var hits = new Random(songSeed);
        var noise = new Random(noiseSeed);
        var samples = new float[(int)(rate * seconds)];
        var decay = 0.015 * rate;

        for (var t = 0.3; t < seconds; t += 0.15 + hits.NextDouble() * 0.45)
        {
            var amplitude = 0.3 + hits.NextDouble() * 0.6;
            var start = (int)(fileTime(t) * rate);
            for (var k = 0; k < (int)(0.08 * rate); k++)
            {
                var i = start + k;
                if (i < 0 || i >= samples.Length) continue;
                samples[i] += (float)(amplitude * (noise.NextDouble() * 2 - 1) * Math.Exp(-k / decay));
            }
        }

        if (withGuitar)
        {
            // Acordes longos com volume que muda devagar: não têm ataques fortes.
            for (var i = 0; i < samples.Length; i++)
            {
                var time = (double)i / rate;
                var level = 0.15 + 0.1 * Math.Sin(time * 0.7);
                samples[i] += (float)(level * (Math.Sin(2 * Math.PI * 196 * time) + 0.5 * Math.Sin(2 * Math.PI * 294 * time)));
            }
        }

        return samples;
    }

    [Theory]
    [InlineData(750, 22_050, 24_000)]   // positivo, taxas diferentes
    [InlineData(-1_200, 16_000, 16_000)] // negativo: a backing entra depois
    [InlineData(0, 16_000, 44_100)]
    public void FindsAKnownOffset(long offsetMs, int originalRate, int backingRate)
    {
        var seconds = 40;
        var original = Song(originalRate, seconds, songSeed: 7, noiseSeed: 1, withGuitar: true, t => t);
        var backing = Song(backingRate, seconds + 2, songSeed: 7, noiseSeed: 2, withGuitar: false, t => t + offsetMs / 1000.0);

        var result = BackingAlignmentService.AnalyzeSamples(original, originalRate, backing, backingRate);

        Assert.InRange(result.OffsetMs, offsetMs - 3, offsetMs + 3);
        Assert.True(result.IsReliable, $"confiança {result.Confidence}");
        Assert.Empty(result.Segments); // música curta: sem medição por trechos
    }

    [Fact]
    public void DetectsDrift_WhenTheBackingRepeatsAPart()
    {
        // Backing 300 ms adiantada no começo; a partir dos 60 s ela tem 400 ms a mais (trecho repetido).
        const int rate = 16_000;
        var original = Song(rate, 120, songSeed: 11, noiseSeed: 3, withGuitar: true, t => t);
        var backing = Song(rate, 121, songSeed: 11, noiseSeed: 4, withGuitar: false, t => t + 0.3 + (t >= 60 ? 0.4 : 0));

        var result = BackingAlignmentService.AnalyzeSamples(original, rate, backing, rate);

        Assert.Equal(3, result.Segments.Count);
        Assert.InRange(result.Segments[0].OffsetMs, 297, 303);
        Assert.InRange(result.Segments[2].OffsetMs, 697, 703);
        Assert.True(result.HasDrift);
        Assert.InRange(result.DriftMs, 395, 405);
    }

    [Fact]
    public void NoDrift_WhenTheWholeSongIsShiftedTheSame()
    {
        const int rate = 16_000;
        var original = Song(rate, 100, songSeed: 5, noiseSeed: 1, withGuitar: true, t => t);
        var backing = Song(rate, 101, songSeed: 5, noiseSeed: 2, withGuitar: false, t => t + 0.42);

        var result = BackingAlignmentService.AnalyzeSamples(original, rate, backing, rate);

        Assert.InRange(result.OffsetMs, 417, 423);
        Assert.False(result.HasDrift);
        Assert.All(result.Segments, s => Assert.InRange(s.OffsetMs, 417, 423));
    }

    [Fact]
    public void DifferentSongs_AreNotReliable()
    {
        const int rate = 16_000;
        var original = Song(rate, 40, songSeed: 1, noiseSeed: 1, withGuitar: true, t => t);
        var other = Song(rate, 40, songSeed: 99, noiseSeed: 2, withGuitar: false, t => t);

        var result = BackingAlignmentService.AnalyzeSamples(original, rate, other, rate);

        Assert.False(result.IsReliable, $"confiança {result.Confidence}");
    }

    [Fact]
    public void Result_DriftIgnoresUnclearSegments()
    {
        var result = new BackingAlignmentResult(100, 0.9,
        [
            new AlignmentSegment(10_000, 100, 0.9),
            new AlignmentSegment(60_000, 900, 0.2), // trecho sem ataques claros: não conta
            new AlignmentSegment(110_000, 120, 0.8)
        ]);
        Assert.Equal(20, result.DriftMs);
        Assert.False(result.HasDrift);
        Assert.True(result.IsReliable);
        Assert.False(new BackingAlignmentResult(0, 0.3, []).IsReliable);
    }

    [Fact]
    public void CrossCorrelation_ViaFft_MatchesTheDirectSum()
    {
        var random = new Random(3);
        var a = Enumerable.Range(0, 300).Select(_ => (float)random.NextDouble() - 0.5f).ToArray();
        var b = Enumerable.Range(0, 280).Select(_ => (float)random.NextDouble() - 0.5f).ToArray();
        var fft = BackingAlignmentService.CrossCorrelateFft(a, b, 50);

        for (var lag = -50; lag <= 50; lag += 7)
        {
            double direct = 0;
            for (var i = 0; i < a.Length; i++)
                if (i + lag >= 0 && i + lag < b.Length) direct += a[i] * b[i + lag];
            Assert.Equal(direct, fft[lag + 50], 3);
        }
    }

    [Fact]
    public async Task AnalyzeAsync_ReadsFiles_ReportsProgress_AndCanBeCanceled()
    {
        var dir = Path.Combine(Path.GetTempPath(), "TANKG_Align_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var originalPath = Path.Combine(dir, "original.wav");
            var backingPath = Path.Combine(dir, "backing.wav");
            WriteWav(originalPath, Song(22_050, 30, 21, 1, true, t => t), 22_050);
            WriteWav(backingPath, Song(16_000, 31, 21, 2, false, t => t + 0.25), 16_000);

            var service = new BackingAlignmentService();
            var reports = new List<double>();
            var result = await service.AnalyzeAsync(originalPath, backingPath, new SyncProgress(reports.Add));
            Assert.InRange(result.OffsetMs, 247, 253);
            Assert.Equal(1, reports[^1]);
            Assert.Equal(reports.OrderBy(r => r), reports); // só avança

            using var cts = new CancellationTokenSource();
            cts.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.AnalyzeAsync(originalPath, backingPath, cancellationToken: cts.Token));

            await Assert.ThrowsAsync<InvalidOperationException>(() => service.AnalyzeAsync(Path.Combine(dir, "nao-existe.wav"), backingPath));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private static void WriteWav(string path, float[] samples, int rate)
    {
        using var writer = new WaveFileWriter(path, WaveFormat.CreateIeeeFloatWaveFormat(rate, 1));
        writer.WriteSamples(samples, 0, samples.Length);
    }

    /// <summary>IProgress que chama na hora (sem contexto de sincronização).</summary>
    private sealed class SyncProgress(Action<double> report) : IProgress<double>
    {
        public void Report(double value) => report(value);
    }
}
