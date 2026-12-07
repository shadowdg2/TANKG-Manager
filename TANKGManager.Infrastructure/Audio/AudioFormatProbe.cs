namespace TANKGManager.Infrastructure.Audio;

/// <summary>Lê a profundidade de bits ORIGINAL do arquivo (16, 24...) a partir do cabeçalho, via TagLib.</summary>
public static class AudioFormatProbe
{
    /// <summary>Bits por amostra do arquivo; 0 quando não se aplica (MP3) ou não foi possível ler.</summary>
    public static int GetSourceBitsPerSample(string filePath)
    {
        try
        {
            using var file = TagLib.File.Create(filePath);
            return file.Properties?.BitsPerSample ?? 0;
        }
        catch (Exception)
        {
            return 0;
        }
    }
}
