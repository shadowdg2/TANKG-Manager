using NAudio.Wave;

namespace TANKGManager.Tests.Audio;

/// <summary>
/// Gera WAVs float de teste com sinal conhecido. O sinal "marcado" grava em cada quadro o próprio
/// número (valor = (quadro + 1) / 2^20, exato em float), para os testes saberem exatamente qual
/// quadro da backing saiu em cada posição.
/// </summary>
internal static class TestSignalWav
{
    private const float Scale = 1 << 20;

    public static float Mark(long frame) => (frame + 1) / Scale;

    /// <summary>Número do quadro gravado numa amostra; -1 para silêncio.</summary>
    public static long FrameOf(float sample) => (long)Math.Round(sample * Scale) - 1;

    public static void CreateMarked(string path, int sampleRate, int channels, int frames) =>
        Create(path, sampleRate, channels, frames, Mark);

    public static void CreateConstant(string path, int sampleRate, int channels, int frames, float value) =>
        Create(path, sampleRate, channels, frames, _ => value);

    public static void Create(string path, int sampleRate, int channels, int frames, Func<long, float> valueAt)
    {
        using var writer = new WaveFileWriter(path, WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, channels));
        var frame = new float[channels];
        for (long i = 0; i < frames; i++)
        {
            Array.Fill(frame, valueAt(i));
            writer.WriteSamples(frame, 0, channels);
        }
    }

    /// <summary>Lê o provedor até o fim e devolve todas as amostras.</summary>
    public static float[] ReadAll(ISampleProvider provider, int blockSamples = 1_000)
    {
        var all = new List<float>();
        var buffer = new float[blockSamples];
        int read;
        while ((read = provider.Read(buffer.AsSpan())) > 0)
            all.AddRange(buffer.AsSpan(0, read).ToArray());
        return all.ToArray();
    }
}
