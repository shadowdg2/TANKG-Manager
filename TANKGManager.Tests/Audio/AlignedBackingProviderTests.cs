using System.Runtime.Versioning;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using TANKGManager.Core.Exceptions;
using TANKGManager.Infrastructure.Audio;

namespace TANKGManager.Tests.Audio;

/// <summary>
/// Alinhamento da backing com a original. Os arquivos usam o sinal "marcado" (cada quadro grava o
/// próprio número), então dá para conferir o quadro exato que sai em cada posição.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class AlignedBackingProviderTests : IDisposable
{
    private const int Rate = 8_000; // 1 ms = 8 quadros
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"tankg_bt_mix_{Guid.NewGuid():N}");
    private static readonly WaveFormat Stereo = WaveFormat.CreateIeeeFloatWaveFormat(Rate, 2);
    private static readonly WaveFormat Mono = WaveFormat.CreateIeeeFloatWaveFormat(Rate, 1);

    public AlignedBackingProviderTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private string MarkedBacking(int frames, int channels = 2, int rate = Rate, string name = "bt.wav")
    {
        var path = Path.Combine(_dir, name);
        TestSignalWav.CreateMarked(path, rate, channels, frames);
        return path;
    }

    private static AlignedBackingProvider Open(string path, WaveFormat target, long timelineFrames, long offsetMs) =>
        new(new AudioFileReader(path), target, timelineFrames, offsetMs);

    [Fact]
    public void Volume_AboveOne_BoostsTheBacking()
    {
        var path = Path.Combine(_dir, "quiet.wav");
        TestSignalWav.CreateConstant(path, Rate, 2, 800, 0.2f);
        using var provider = Open(path, Stereo, 800, 0);

        provider.Volume = 1.5f;
        var samples = TestSignalWav.ReadAll(provider);

        Assert.All(samples, s => Assert.Equal(0.3f, s, 0.0001f));
    }

    [Fact]
    public void ZeroOffset_PlaysBackingFrameForFrame()
    {
        using var p = Open(MarkedBacking(4_000), Stereo, timelineFrames: 4_000, offsetMs: 0);
        var samples = TestSignalWav.ReadAll(p);

        Assert.Equal(4_000 * 2, samples.Length);
        for (var f = 0; f < 4_000; f += 397)
        {
            Assert.Equal(f, TestSignalWav.FrameOf(samples[2 * f]));
            Assert.Equal(f, TestSignalWav.FrameOf(samples[2 * f + 1]));
        }
    }

    [Fact]
    public void PositiveOffset_SkipsTheStartOfTheBacking()
    {
        // +250 ms = 2.000 quadros: no início da original já toca o quadro 2.000 da backing.
        using var p = Open(MarkedBacking(10_000), Stereo, timelineFrames: 4_000, offsetMs: 250);
        var samples = TestSignalWav.ReadAll(p);

        Assert.Equal(4_000 * 2, samples.Length); // termina junto com a original
        Assert.Equal(2_000, TestSignalWav.FrameOf(samples[0]));
        Assert.Equal(2_000 + 3_999, TestSignalWav.FrameOf(samples[^1]));
    }

    [Fact]
    public void NegativeOffset_SilenceUntilTheBackingStarts()
    {
        // -250 ms: a backing só entra no quadro 2.000 da original.
        using var p = Open(MarkedBacking(10_000), Stereo, timelineFrames: 4_000, offsetMs: -250);
        var samples = TestSignalWav.ReadAll(p, blockSamples: 1_234); // blocos que cortam a fronteira

        Assert.Equal(4_000 * 2, samples.Length);
        Assert.All(samples[..(2_000 * 2)], s => Assert.Equal(0f, s));
        Assert.Equal(0, TestSignalWav.FrameOf(samples[2_000 * 2]));
        Assert.Equal(1_999, TestSignalWav.FrameOf(samples[^1]));
    }

    [Fact]
    public void ShorterBacking_EndsInSilence_UntilTheOriginalEnds()
    {
        using var p = Open(MarkedBacking(1_000), Stereo, timelineFrames: 3_000, offsetMs: 0);
        var samples = TestSignalWav.ReadAll(p);

        Assert.Equal(3_000 * 2, samples.Length);
        Assert.Equal(999, TestSignalWav.FrameOf(samples[999 * 2]));
        Assert.All(samples[(1_000 * 2)..], s => Assert.Equal(0f, s));
    }

    [Fact]
    public void PositiveOffsetBeyondBackingLength_IsAllSilence()
    {
        using var p = Open(MarkedBacking(800), Stereo, timelineFrames: 2_000, offsetMs: 1_000);
        var samples = TestSignalWav.ReadAll(p);

        Assert.Equal(2_000 * 2, samples.Length);
        Assert.All(samples, s => Assert.Equal(0f, s));
    }

    [Fact]
    public void SeekAndLiveOffsetChange_RealignTheBacking()
    {
        using var p = Open(MarkedBacking(20_000), Stereo, timelineFrames: 16_000, offsetMs: 100); // 800 quadros
        var buffer = new float[64];

        p.SeekTimeline(5_000);
        p.Read(buffer);
        Assert.Equal(5_800, TestSignalWav.FrameOf(buffer[0]));
        Assert.Equal(5_032, p.TimelineFrame);

        // Ajuste fino ao vivo: -10 ms (= -80 quadros) a partir da posição atual.
        p.OffsetMs = -10;
        Assert.Equal(-10, p.OffsetMs);
        p.Read(buffer);
        Assert.Equal(5_032 - 80, TestSignalWav.FrameOf(buffer[0]));

        // Seek para antes do início da backing: silêncio, depois o quadro 0.
        p.SeekTimeline(40);
        p.Read(buffer); // quadros 40..71 da linha do tempo; backing entra no 80
        Assert.All(buffer, s => Assert.Equal(0f, s));
        p.Read(buffer.AsSpan(0, 32)); // 72..87
        Assert.Equal(0f, buffer[0]);
        Assert.Equal(0, TestSignalWav.FrameOf(buffer[16])); // quadro 80

        // Seek para depois do fim: nada mais a ler.
        p.SeekTimeline(99_999);
        Assert.Equal(16_000, p.TimelineFrame);
        Assert.Equal(0, p.Read(buffer));
    }

    [Fact]
    public void MonoBacking_IsSpreadToBothChannels_AndStereoIsFoldedToMono()
    {
        using (var mono = Open(MarkedBacking(500, channels: 1, name: "mono.wav"), Stereo, 500, 0))
        {
            var s = TestSignalWav.ReadAll(mono);
            Assert.Equal(1_000, s.Length);
            Assert.Equal(s[200], s[201]);
            Assert.Equal(100, TestSignalWav.FrameOf(s[200]));
        }

        using (var stereo = Open(MarkedBacking(500, channels: 2, name: "stereo.wav"), Mono, 500, 0))
        {
            var s = TestSignalWav.ReadAll(stereo);
            Assert.Equal(500, s.Length);
            Assert.Equal(100, TestSignalWav.FrameOf(s[100])); // média de L e R iguais
        }
    }

    [Fact]
    public void BackingAtAnotherSampleRate_IsResampled_KeepingTheTimeline()
    {
        // Backing a 16 kHz, original a 8 kHz. Degrau em 1 s na backing; offset +250 ms
        // → o degrau deve aparecer em 0,75 s da linha do tempo (6.000 quadros a 8 kHz).
        var path = Path.Combine(_dir, "step16k.wav");
        TestSignalWav.Create(path, 16_000, 2, 32_000, f => f < 16_000 ? 0f : 0.5f);

        using var p = Open(path, Stereo, timelineFrames: 12_000, offsetMs: 250);
        var samples = TestSignalWav.ReadAll(p);

        Assert.Equal(12_000 * 2, samples.Length);
        var firstLoud = Array.FindIndex(samples, s => s > 0.25f) / 2;
        Assert.InRange(firstLoud, 6_000 - 16, 6_000 + 16); // ±2 ms (atraso do filtro do reamostrador)
        Assert.InRange(samples[^1], 0.49f, 0.51f);
    }

    [Fact]
    public void RejectsMoreThanTwoChannelsWhenTheyDiffer()
    {
        var path = Path.Combine(_dir, "quad.wav");
        TestSignalWav.CreateConstant(path, Rate, 4, 100, 0.1f);
        var reader = new AudioFileReader(path);
        try
        {
            Assert.Throws<UnsupportedAudioFormatException>(() => new AlignedBackingProvider(reader, Stereo, 100, 0));
        }
        finally
        {
            reader.Dispose();
        }
    }

    [Fact]
    public void Mixer_SumsBothChannels_WithGains_AndEndsTogetherWithTheOriginal()
    {
        // O mesmo encadeamento do NAudioEngine: MixingSampleProvider(original, backing alinhada).
        var originalPath = Path.Combine(_dir, "orig.wav");
        var backingPath = Path.Combine(_dir, "longbt.wav");
        TestSignalWav.CreateConstant(originalPath, Rate, 2, 3_000, 0.25f);
        TestSignalWav.CreateConstant(backingPath, Rate, 2, 9_000, 0.5f); // backing mais longa

        using var original = new AudioFileReader(originalPath);
        var timelineFrames = original.Length / original.WaveFormat.BlockAlign;
        using var backing = new AlignedBackingProvider(new AudioFileReader(backingPath), original.WaveFormat, timelineFrames, offsetMs: -125); // entra no quadro 1.000

        var mixer = new MixingSampleProvider(original.WaveFormat) { ReadFully = false };
        mixer.AddMixerInput((ISampleProvider)original);
        mixer.AddMixerInput(backing);

        original.Volume = 1f;
        backing.Volume = 0.5f;
        var samples = TestSignalWav.ReadAll(mixer, blockSamples: 700);

        Assert.Equal(3_000 * 2, samples.Length);                 // fim = fim da original
        Assert.Equal(0.25f, samples[500 * 2], 5);                // só a original
        Assert.Equal(0.25f + 0.25f, samples[2_000 * 2], 5);      // original + backing a 50%

        // Chave em "Backing": original muda para 0, sem recriar nada.
        original.Position = 0;
        backing.SeekTimeline(0);
        mixer.AddMixerInput((ISampleProvider)original);
        mixer.AddMixerInput(backing);
        original.Volume = 0f;
        backing.Volume = 1f;
        var backingOnly = TestSignalWav.ReadAll(mixer, blockSamples: 700);
        Assert.Equal(0f, backingOnly[500 * 2], 5);
        Assert.Equal(0.5f, backingOnly[2_000 * 2], 5);
    }
}
