using System.Collections.Concurrent;
using System.Runtime.Versioning;
using NAudio.Wave;
using TANKGManager.Core.Models;
using TANKGManager.Core.Services;
using TANKGManager.Core.Utils;

namespace TANKGManager.Infrastructure.Audio;

/// <summary>
/// Gera a forma de onda com o MESMO decodificador do player (<see cref="AudioFileReader"/>),
/// garantindo que a duração do waveform bata com a do Master Clock.
/// A decodificação roda em segundo plano e o resultado fica em cache por hash do arquivo
/// (um relink do mesmo arquivo reaproveita o cache).
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class NAudioWaveformService : IWaveformService
{
    /// <summary>Resolução fixa: 4000 picos bastam para larguras de tela comuns e são leves de desenhar.</summary>
    public const int DefaultBucketCount = 4000;

    private readonly ConcurrentDictionary<string, WaveformData> _cache = new();
    private readonly int _bucketCount;

    public NAudioWaveformService(int bucketCount = DefaultBucketCount)
    {
        _bucketCount = bucketCount > 0 ? bucketCount : DefaultBucketCount;
    }

    public async Task<WaveformData?> GetWaveformAsync(Track track, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(track);

        var cacheKey = string.IsNullOrWhiteSpace(track.FileHash) ? track.FilePath : track.FileHash;
        if (track.IsOffline)
            return _cache.TryGetValue(cacheKey, out var offlineCached) ? offlineCached : null;
        return await GetCachedAsync(cacheKey, track.FilePath, cancellationToken);
    }

    public Task<WaveformData?> GetFileWaveformAsync(string filePath, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        return GetCachedAsync("file:" + Path.GetFullPath(filePath).ToUpperInvariant(), filePath, cancellationToken);
    }

    private async Task<WaveformData?> GetCachedAsync(string cacheKey, string filePath, CancellationToken cancellationToken)
    {
        if (_cache.TryGetValue(cacheKey, out var cached))
            return cached;

        if (!File.Exists(filePath))
            return null;

        try
        {
            var data = await Task.Run(() => Decode(filePath, cancellationToken), cancellationToken);
            _cache[cacheKey] = data;
            return data;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception)
        {
            // Arquivo corrompido/formato não suportado: a timeline continua funcionando sem waveform.
            return null;
        }
    }

    private WaveformData Decode(string filePath, CancellationToken cancellationToken)
    {
        using var reader = new AudioFileReader(filePath);
        var blockAlign = Math.Max(1, reader.WaveFormat.BlockAlign);
        var totalFrames = reader.Length / blockAlign;

        var peaks = WaveformPeakCalculator.Compute(reader, totalFrames, _bucketCount, cancellationToken);
        var durationMs = (long)Math.Round(reader.TotalTime.TotalMilliseconds);

        return new WaveformData(WaveformMath.Normalize(peaks), durationMs);
    }
}
