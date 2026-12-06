using System.Text;

namespace TANKGManager.Tests.Import;

/// <summary>
/// Utilitário para gerar arquivos WAV PCM mínimos válidos em testes automatizados.
/// </summary>
internal static class TestWavGenerator
{
    public static void CreateSilentWav(string filePath, int durationMs = 500, int sampleRate = 8000)
    {
        const short channels = 1;
        const short bitsPerSample = 16;
        var byteRate = sampleRate * channels * (bitsPerSample / 8);
        var blockAlign = (short)(channels * (bitsPerSample / 8));
        var numSamples = (int)(sampleRate * (durationMs / 1000.0));
        var dataSize = numSamples * blockAlign;

        using var fs = new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.None);
        using var writer = new BinaryWriter(fs, Encoding.ASCII);

        writer.Write("RIFF"u8);
        writer.Write(36 + dataSize);
        writer.Write("WAVE"u8);

        writer.Write("fmt "u8);
        writer.Write(16); // PCM subchunk size
        writer.Write((short)1); // PCM format
        writer.Write(channels);
        writer.Write(sampleRate);
        writer.Write(byteRate);
        writer.Write(blockAlign);
        writer.Write(bitsPerSample);

        writer.Write("data"u8);
        writer.Write(dataSize);
        writer.Write(new byte[dataSize]);
    }
}
