using System.Security.Cryptography;
using TANKGManager.Core.Exceptions;
using TANKGManager.Core.Services;

namespace TANKGManager.Infrastructure.Import;

/// <summary>
/// Calculador de hash SHA-256 via leitura em stream para evitar carregar o arquivo inteiro na memória.
/// </summary>
public sealed class Sha256FileHasher : IFileHasher
{
    private const int BufferSize = 81920;

    public async Task<string> ComputeSha256Async(string filePath, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            throw new ArgumentException("O caminho do arquivo é obrigatório.", nameof(filePath));

        if (!File.Exists(filePath))
            throw new AudioFileAccessException($"Arquivo não encontrado para cálculo de hash: '{filePath}'.");

        try
        {
            await using var stream = new FileStream(
                filePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                BufferSize,
                useAsync: true);

            var hashBytes = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
            return Convert.ToHexStringLower(hashBytes);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new AudioFileAccessException($"Erro ao acessar o arquivo '{filePath}' para cálculo de hash.", ex);
        }
    }
}
