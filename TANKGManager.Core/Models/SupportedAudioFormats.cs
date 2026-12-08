namespace TANKGManager.Core.Models;

/// <summary>
/// Define as extensões de áudio suportadas na versão inicial do aplicativo.
/// </summary>
public static class SupportedAudioFormats
{
    public static readonly IReadOnlySet<string> Extensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        ".mp3",
        ".wav",
        ".flac"
    };

    /// <summary>
    /// Formatos aceitos para backing tracks: os da biblioteca mais o .m4a, formato comum
    /// dos áudios baixados do YouTube (o Windows decodifica AAC nativamente).
    /// </summary>
    public static readonly IReadOnlySet<string> BackingExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        ".mp3",
        ".wav",
        ".flac",
        ".m4a"
    };

    /// <summary>
    /// Formatos que também aparecem em downloads do YouTube, mas que o Windows não decodifica
    /// sem codecs extras: o app avisa e sugere converter para MP3.
    /// </summary>
    public static readonly IReadOnlySet<string> ConvertBeforeUseExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        ".webm",
        ".opus"
    };

    public static bool IsSupported(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            return false;

        return Extensions.Contains(Path.GetExtension(filePath));
    }

    public static bool IsSupportedForBacking(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            return false;

        return BackingExtensions.Contains(Path.GetExtension(filePath));
    }

    /// <summary>Verdadeiro para .webm/.opus: o arquivo precisa ser convertido para MP3 antes.</summary>
    public static bool RequiresConversion(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            return false;

        return ConvertBeforeUseExtensions.Contains(Path.GetExtension(filePath));
    }
}
