using System.Globalization;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using TANKGManager.Core.Localization;

namespace TANKGManager.Infrastructure.Audio;

/// <summary>Formato escolhido para o modo exclusivo: o que tocar e como descrever.</summary>
public sealed record ExclusiveFormatPlan(IWaveProvider Provider, WaveFormat Format, int OutputBits, string Description);

/// <summary>
/// Escolhe o formato do modo exclusivo (bit-perfect), como o foobar2000 faz com WASAPI exclusivo:
///
/// 1. Mesma TAXA DE AMOSTRAGEM e mesmos canais do arquivo: nada de reamostragem.
/// 2. Profundidade de bits MAIOR OU IGUAL à do arquivo. O decodificador entrega amostras em
///    float de 32 bits, que representa exatamente qualquer valor de 16 ou 24 bits. Por isso,
///    converter de volta para o inteiro original devolve os MESMOS bits do arquivo. Enviar um
///    arquivo de 16 bits em 24 bits apenas acrescenta zeros: continua bit-perfect.
/// 3. Testa primeiro o formato simples e depois o WAVE_FORMAT_EXTENSIBLE (exigido por muitos
///    drivers em 24 bits). Só usa um formato que o dispositivo confirme aceitar EXATAMENTE;
///    assim, o NAudio nunca precisa inserir um reamostrador escondido.
/// </summary>
public static class ExclusiveFormatPlanner
{
    public static ExclusiveFormatPlan? Choose(ISampleProvider source, int sourceBitsPerSample, Func<WaveFormat, bool> isSupported)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(isSupported);

        var rate = source.WaveFormat.SampleRate;
        var channels = source.WaveFormat.Channels;
        var sourceBits = sourceBitsPerSample > 0 ? sourceBitsPerSample : 16;

        foreach (var bits in new[] { 16, 24, 32 }.Where(b => b >= sourceBits))
        {
            foreach (var format in CandidateFormats(rate, bits, channels))
            {
                bool supported;
                try { supported = isSupported(format); }
                catch (Exception) { supported = false; }
                if (!supported) continue;

                var provider = new FormatOverrideProvider(CreateProvider(source, bits), format);
                return new ExclusiveFormatPlan(provider, format, bits, Describe(rate, sourceBits, bits));
            }
        }

        return null;
    }

    private static IEnumerable<WaveFormat> CandidateFormats(int rate, int bits, int channels)
    {
        if (bits == 32)
        {
            // 32 bits em ponto flutuante (carrega 16/24 bits sem perda).
            yield return WaveFormat.CreateIeeeFloatWaveFormat(rate, channels);
            yield break;
        }

        yield return new WaveFormat(rate, bits, channels);
        yield return new WaveFormatExtensible(rate, bits, channels);
    }

    private static IWaveProvider CreateProvider(ISampleProvider source, int bits) => bits switch
    {
        16 or 24 => new ExactPcmProvider(source, bits),
        _ => new SampleToWaveProvider(source)
    };

    public static string Describe(int sampleRate, int sourceBits, int outputBits)
    {
        var khz = (sampleRate / 1000.0).ToString("0.###", Loc.Culture);
        var text = Loc.T("Output_BitPerfect", khz, sourceBits);
        return outputBits == sourceBits ? text : Loc.T("Output_SentAs", text, outputBits == 32 ? Loc.T("Output_32Float") : Loc.T("Output_Bits", outputBits));
    }

    /// <summary>
    /// Converte float → inteiro PCM de forma EXATA: o decodificador do NAudio gera o float dividindo
    /// o inteiro original por 2^(bits−1); aqui multiplicamos pelo mesmo valor e arredondamos,
    /// devolvendo exatamente o inteiro do arquivo. (Os conversores prontos do NAudio usam 32767 e
    /// truncam, o que altera os bits; um teste automatizado detectou isso.)
    /// </summary>
    internal sealed class ExactPcmProvider(ISampleProvider source, int bits) : IWaveProvider
    {
        private readonly int _bytesPerSample = bits / 8;
        private readonly double _scale = 1L << (bits - 1);
        private readonly long _max = (1L << (bits - 1)) - 1;
        private readonly long _min = -(1L << (bits - 1));
        private float[] _floats = [];

        public WaveFormat WaveFormat { get; } = new(source.WaveFormat.SampleRate, bits, source.WaveFormat.Channels);

        public int Read(Span<byte> buffer)
        {
            var samplesNeeded = buffer.Length / _bytesPerSample;
            if (_floats.Length < samplesNeeded) _floats = new float[samplesNeeded];

            var read = source.Read(_floats.AsSpan(0, samplesNeeded));
            for (var i = 0; i < read; i++)
            {
                var value = (long)Math.Round(_floats[i] * _scale);
                value = Math.Clamp(value, _min, _max);
                var o = i * _bytesPerSample;
                buffer[o] = (byte)value;
                buffer[o + 1] = (byte)(value >> 8);
                if (_bytesPerSample == 3) buffer[o + 2] = (byte)(value >> 16);
            }
            return read * _bytesPerSample;
        }
    }

    /// <summary>Repassa as amostras sem alterá-las, apenas declarando o formato aceito pelo driver.</summary>
    private sealed class FormatOverrideProvider(IWaveProvider inner, WaveFormat format) : IWaveProvider
    {
        public WaveFormat WaveFormat { get; } = format;
        public int Read(Span<byte> buffer) => inner.Read(buffer);
    }
}
