using System.Collections.Concurrent;
using TANKGManager.Core.Models;
using TANKGManager.Core.Services;

namespace TANKGManager.Infrastructure.Library;

/// <summary>
/// Extrai a capa embutida nos metadados (ID3 APIC, FLAC PICTURE etc.) via TagLibSharp
/// e a grava num cache em disco, nomeado pelo hash do arquivo de áudio.
///
/// - Extração preguiçosa: só acontece quando a capa é pedida (funciona para faixas já importadas).
/// - Relink do mesmo arquivo reaproveita o cache (mesmo hash).
/// - Resultado negativo (sem capa) também fica em memória para não reler o arquivo.
/// </summary>
public sealed class TagLibAlbumArtService : IAlbumArtService
{
    private readonly string _cacheDirectory;
    private readonly ConcurrentDictionary<string, string?> _memoryCache = new();
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _locks = new();

    public TagLibAlbumArtService(string cacheDirectory)
    {
        if (string.IsNullOrWhiteSpace(cacheDirectory))
            throw new ArgumentException("O diretório de cache é obrigatório.", nameof(cacheDirectory));
        _cacheDirectory = cacheDirectory;
    }

    public async Task<string?> GetAlbumArtPathAsync(Track track, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(track);

        var key = BuildCacheKey(track);
        if (_memoryCache.TryGetValue(key, out var known))
            return known;

        // Uma extração por arquivo de cada vez (várias telas podem pedir a mesma capa).
        var gate = _locks.GetOrAdd(key, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (_memoryCache.TryGetValue(key, out known))
                return known;

            var existing = FindCachedFile(key);
            if (existing is not null)
            {
                _memoryCache[key] = existing;
                return existing;
            }

            if (track.IsOffline || !File.Exists(track.FilePath))
                return null; // não memoriza: o arquivo pode voltar após relink

            var path = await Task.Run(() => ExtractToCache(track.FilePath, key), cancellationToken);
            _memoryCache[key] = path;
            return path;
        }
        finally
        {
            gate.Release();
        }
    }

    private string? FindCachedFile(string key)
    {
        if (!Directory.Exists(_cacheDirectory))
            return null;
        return Directory.EnumerateFiles(_cacheDirectory, key + ".*").FirstOrDefault();
    }

    private string? ExtractToCache(string audioPath, string key)
    {
        try
        {
            using var file = TagLib.File.Create(audioPath);
            var pictures = file.Tag.Pictures;
            if (pictures is null || pictures.Length == 0)
                return null;

            var picture = pictures.FirstOrDefault(p => p.Type == TagLib.PictureType.FrontCover) ?? pictures[0];
            var bytes = picture.Data?.Data;
            if (bytes is null || bytes.Length == 0)
                return null;

            Directory.CreateDirectory(_cacheDirectory);
            var target = Path.Combine(_cacheDirectory, key + GetExtension(picture.MimeType, bytes));

            // Grava num arquivo temporário e renomeia: nunca deixa uma imagem pela metade no cache.
            var temp = target + ".tmp";
            File.WriteAllBytes(temp, bytes);
            File.Move(temp, target, overwrite: true);
            return target;
        }
        catch (Exception)
        {
            // Tag corrompida / formato não suportado: segue sem capa.
            return null;
        }
    }

    private static string BuildCacheKey(Track track)
    {
        var raw = string.IsNullOrWhiteSpace(track.FileHash) ? track.Id.ToString("N") : track.FileHash;
        var safe = new string(raw.Where(char.IsLetterOrDigit).ToArray());
        return safe.Length > 0 ? safe : track.Id.ToString("N");
    }

    /// <summary>Extensão pelo MIME declarado; se ausente, pela assinatura dos bytes.</summary>
    public static string GetExtension(string? mimeType, byte[] bytes)
    {
        var mime = mimeType?.ToLowerInvariant() ?? string.Empty;
        if (mime.Contains("png")) return ".png";
        if (mime.Contains("jpeg") || mime.Contains("jpg")) return ".jpg";
        if (mime.Contains("bmp")) return ".bmp";
        if (mime.Contains("gif")) return ".gif";

        if (bytes.Length >= 4 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47) return ".png";
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xD8) return ".jpg";
        if (bytes.Length >= 2 && bytes[0] == 0x42 && bytes[1] == 0x4D) return ".bmp";
        if (bytes.Length >= 3 && bytes[0] == 0x47 && bytes[1] == 0x49 && bytes[2] == 0x46) return ".gif";
        return ".img";
    }
}
