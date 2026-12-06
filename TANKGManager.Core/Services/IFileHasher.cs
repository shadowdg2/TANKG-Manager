namespace TANKGManager.Core.Services;

/// <summary>
/// Contrato para cálculo de hash criptográfico de arquivos via stream.
/// </summary>
public interface IFileHasher
{
    Task<string> ComputeSha256Async(string filePath, CancellationToken cancellationToken = default);
}
