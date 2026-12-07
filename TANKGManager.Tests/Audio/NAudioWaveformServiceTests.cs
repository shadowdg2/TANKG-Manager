using System.Runtime.Versioning;
using NAudio.Wave;
using TANKGManager.Core.Models;
using TANKGManager.Infrastructure.Audio;

namespace TANKGManager.Tests.Audio;

[SupportedOSPlatform("windows")]
public sealed class NAudioWaveformServiceTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "tankg-waveform-" + Guid.NewGuid().ToString("N"));

    public NAudioWaveformServiceTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* limpeza best-effort */ }
    }

    /// <summary>WAV mono de 1s: primeira metade em silêncio, segunda metade com amplitude 0,5.</summary>
    private string CreateHalfSilentWav()
    {
        var path = Path.Combine(_dir, "half.wav");
        const int sampleRate = 8000;
        using var writer = new WaveFileWriter(path, WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, 1));
        var samples = new float[sampleRate];
        for (var i = sampleRate / 2; i < sampleRate; i++)
            samples[i] = (i % 2 == 0) ? 0.5f : -0.5f;
        writer.WriteSamples(samples, 0, samples.Length);
        return path;
    }

    private static Track TrackFor(string path, bool offline = false, string hash = "hash") =>
        new(Guid.NewGuid(), path, hash, "T", "A", "Al", 1, 1000, offline, DateTimeOffset.UtcNow);

    [Fact]
    public async Task GetWaveform_DecodesFile_AndNormalizesPeaks()
    {
        var service = new NAudioWaveformService(bucketCount: 10);

        var data = await service.GetWaveformAsync(TrackFor(CreateHalfSilentWav()));

        Assert.NotNull(data);
        Assert.Equal(10, data.Peaks.Length);
        Assert.All(data.Peaks[..5], p => Assert.Equal(0f, p));   // silêncio
        Assert.All(data.Peaks[5..], p => Assert.Equal(1f, p));   // 0,5 normalizado → 1
        Assert.InRange(data.DurationMs, 990, 1010);
    }

    [Fact]
    public async Task GetWaveform_UsesCache_ForSameFileHash()
    {
        var service = new NAudioWaveformService(bucketCount: 10);
        var track = TrackFor(CreateHalfSilentWav(), hash: "same-hash");

        var first = await service.GetWaveformAsync(track);
        var second = await service.GetWaveformAsync(track);

        Assert.Same(first, second);
    }

    [Fact]
    public async Task GetWaveform_ReturnsNull_ForOfflineOrMissingFile()
    {
        var service = new NAudioWaveformService();

        Assert.Null(await service.GetWaveformAsync(TrackFor(Path.Combine(_dir, "missing.wav"))));
        Assert.Null(await service.GetWaveformAsync(TrackFor(CreateHalfSilentWav(), offline: true, hash: "offline")));
    }

    [Fact]
    public async Task GetWaveform_ReturnsNull_ForCorruptFile()
    {
        var path = Path.Combine(_dir, "corrupt.wav");
        await File.WriteAllTextAsync(path, "isto não é áudio");
        var service = new NAudioWaveformService();

        Assert.Null(await service.GetWaveformAsync(TrackFor(path, hash: "corrupt")));
    }
}
