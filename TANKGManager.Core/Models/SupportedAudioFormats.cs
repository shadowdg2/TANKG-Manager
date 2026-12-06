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

    public static bool IsSupported(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            return false;

        return Extensions.Contains(Path.GetExtension(filePath));
    }
}
