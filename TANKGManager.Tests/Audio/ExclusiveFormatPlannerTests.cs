using NAudio.Wave;
using TANKGManager.Infrastructure.Audio;

namespace TANKGManager.Tests.Audio;

public sealed class ExclusiveFormatPlannerTests
{
    private sealed class FakeSource(int rate, int channels) : ISampleProvider
    {
        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(rate, channels);
        public int Read(Span<float> buffer) { buffer.Clear(); return buffer.Length; }
    }

    private static bool IsPcm(WaveFormat f, int bits) =>
        f.BitsPerSample == bits && f.Encoding is WaveFormatEncoding.Pcm or WaveFormatEncoding.Extensible;

    [Fact]
    public void Choose_KeepsTheFileSampleRateAndChannels()
    {
        var plan = ExclusiveFormatPlanner.Choose(new FakeSource(44100, 2), 16, _ => true);

        Assert.NotNull(plan);
        Assert.Equal(44100, plan.Format.SampleRate);
        Assert.Equal(2, plan.Format.Channels);
        Assert.Equal(16, plan.OutputBits);
        Assert.Equal("Bit-perfect · 44,1 kHz · 16 bits", plan.Description);
    }

    [Fact]
    public void Choose_NeverReducesBitDepth()
    {
        // Arquivo de 24 bits: 16 bits perderia informação, então nem é testado.
        var tested = new List<int>();
        var plan = ExclusiveFormatPlanner.Choose(new FakeSource(96000, 2), 24, f => { tested.Add(f.BitsPerSample); return IsPcm(f, 24); });

        Assert.DoesNotContain(16, tested);
        Assert.Equal(24, plan!.OutputBits);
        Assert.Equal("Bit-perfect · 96 kHz · 24 bits", plan.Description);
    }

    [Fact]
    public void Choose_PadsToHigherDepthWhenDeviceRequiresIt()
    {
        var plan = ExclusiveFormatPlanner.Choose(new FakeSource(48000, 2), 16, f => IsPcm(f, 24));

        Assert.Equal(24, plan!.OutputBits);
        Assert.Equal("Bit-perfect · 48 kHz · 16 bits (enviado em 24 bits)", plan.Description);
    }

    [Fact]
    public void Choose_TriesExtensibleFormatWhenPlainIsRejected()
    {
        var plan = ExclusiveFormatPlanner.Choose(new FakeSource(44100, 2), 24,
            f => f.Encoding == WaveFormatEncoding.Extensible && f.BitsPerSample == 24);

        Assert.Equal(WaveFormatEncoding.Extensible, plan!.Format.Encoding);
        Assert.Equal(WaveFormatEncoding.Extensible, plan.Provider.WaveFormat.Encoding);
    }

    [Fact]
    public void Choose_ReturnsNull_WhenDeviceDoesNotAcceptTheSampleRate()
    {
        // Ex.: placa que só aceita 48 kHz e arquivo de 44,1 kHz → não reamostra; cai para o modo compartilhado.
        Assert.Null(ExclusiveFormatPlanner.Choose(new FakeSource(44100, 2), 16, f => f.SampleRate == 48000));
        Assert.Null(ExclusiveFormatPlanner.Choose(new FakeSource(44100, 2), 16, _ => throw new InvalidOperationException()));
    }

    [Fact]
    public void Choose_UnknownSourceDepth_AssumesSixteenBits()
    {
        Assert.Equal(16, ExclusiveFormatPlanner.Choose(new FakeSource(44100, 2), 0, _ => true)!.OutputBits);
    }

    [Fact]
    public void Provider_PassesSamplesThroughUnchanged_At16Bits()
    {
        // Valores de 16 bits representados em float devem voltar exatamente iguais.
        short[] original = [0, 1, -1, 12345, -32768, 32767];
        var source = new ArraySource(original.Select(v => v / 32768f).ToArray());
        var plan = ExclusiveFormatPlanner.Choose(source, 16, f => IsPcm(f, 16))!;

        var bytes = new byte[original.Length * 2];
        plan.Provider.Read(bytes.AsSpan());
        var roundTrip = Enumerable.Range(0, original.Length).Select(i => BitConverter.ToInt16(bytes, i * 2)).ToArray();

        Assert.Equal(original, roundTrip);
    }

    [Fact]
    public void Provider_PassesSamplesThroughUnchanged_At24Bits()
    {
        int[] original = [0, 1, -1, 4_000_001, -8_388_608, 8_388_607];
        var source = new ArraySource(original.Select(v => v / 8388608f).ToArray());
        var plan = ExclusiveFormatPlanner.Choose(source, 24, f => IsPcm(f, 24))!;

        var bytes = new byte[original.Length * 3];
        plan.Provider.Read(bytes.AsSpan());
        var roundTrip = Enumerable.Range(0, original.Length)
            .Select(i => (bytes[i * 3] | bytes[i * 3 + 1] << 8 | (sbyte)bytes[i * 3 + 2] << 16))
            .ToArray();

        Assert.Equal(original, roundTrip);
    }

    [Fact]
    public void Provider_SixteenBitFileSentAs24Bits_IsExactlyShifted()
    {
        short[] original = [1, -1, 32767, -32768];
        var source = new ArraySource(original.Select(v => v / 32768f).ToArray());
        var plan = ExclusiveFormatPlanner.Choose(source, 16, f => IsPcm(f, 24))!;

        var bytes = new byte[original.Length * 3];
        plan.Provider.Read(bytes.AsSpan());
        var values = Enumerable.Range(0, original.Length)
            .Select(i => bytes[i * 3] | bytes[i * 3 + 1] << 8 | (sbyte)bytes[i * 3 + 2] << 16).ToArray();

        Assert.Equal(original.Select(v => v * 256).ToArray(), values); // mesmos bits + 8 zeros
    }

    private sealed class ArraySource(float[] samples) : ISampleProvider
    {
        private int _pos;
        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(44100, 1);
        public int Read(Span<float> buffer)
        {
            var n = Math.Min(buffer.Length, samples.Length - _pos);
            samples.AsSpan(_pos, n).CopyTo(buffer);
            _pos += n;
            return n;
        }
    }
}
