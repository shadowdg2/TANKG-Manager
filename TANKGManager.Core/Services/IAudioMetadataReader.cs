using TANKGManager.Core.Models;

namespace TANKGManager.Core.Services;

/// <summary>
/// Contrato para leitura de metadados e duração de arquivos de áudio.
/// </summary>
public interface IAudioMetadataReader
{
    AudioMetadata ReadMetadata(string filePath);
}
