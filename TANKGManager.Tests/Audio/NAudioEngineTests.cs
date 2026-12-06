using System.Runtime.Versioning;
using TANKGManager.Core.Exceptions;
using TANKGManager.Core.Models;
using TANKGManager.Infrastructure.Audio;
using TANKGManager.Tests.Import;

namespace TANKGManager.Tests.Audio;

[SupportedOSPlatform("windows")]
public sealed class NAudioEngineTests : IDisposable
{
    private readonly string _tempDir;

    public NAudioEngineTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"tankg_audio_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    private static Track CreateTrack(string filePath, bool isOffline = false, long durationMs = 2000)
    {
        return new Track(
            Guid.NewGuid(),
            filePath,
            $"hash-{Guid.NewGuid():N}",
            "Audio Test",
            "Artist",
            "Album",
            1,
            durationMs,
            isOffline,
            DateTimeOffset.UtcNow);
    }

    [Fact]
    public async Task LoadAsync_LoadsValidWavAndReadsTotalDurationMs()
    {
        var wavPath = Path.Combine(_tempDir, "valid_2s.wav");
        TestWavGenerator.CreateSilentWav(wavPath, durationMs: 2000);

        using var engine = new NAudioEngine();
        var track = CreateTrack(wavPath);

        await engine.LoadAsync(track);

        Assert.Equal(track.Id, engine.CurrentTrackId);
        Assert.Equal(PlaybackState.Stopped, engine.State);
        Assert.Equal(0, engine.CurrentPositionMs);
        Assert.InRange(engine.TotalDurationMs, 1950, 2050);
    }

    [Fact]
    public async Task LoadAsync_RejectsOfflineAndMissingFiles()
    {
        var wavPath = Path.Combine(_tempDir, "offline.wav");
        TestWavGenerator.CreateSilentWav(wavPath, durationMs: 500);

        using var engine = new NAudioEngine();

        var offlineTrack = CreateTrack(wavPath, isOffline: true);
        await Assert.ThrowsAsync<AudioFileAccessException>(() => engine.LoadAsync(offlineTrack));

        var missingTrack = CreateTrack(Path.Combine(_tempDir, "does_not_exist.wav"), isOffline: false);
        await Assert.ThrowsAsync<AudioFileAccessException>(() => engine.LoadAsync(missingTrack));
    }

    [Fact]
    public async Task Seek_UpdatesCurrentPositionMsAndClampsOutOfRangeValues()
    {
        var wavPath = Path.Combine(_tempDir, "seek_test.wav");
        TestWavGenerator.CreateSilentWav(wavPath, durationMs: 2000);

        using var engine = new NAudioEngine();
        var trackEndedFired = false;
        engine.TrackEnded += (_, _) => trackEndedFired = true;

        await engine.LoadAsync(CreateTrack(wavPath));

        engine.Seek(1250);
        Assert.InRange(engine.CurrentPositionMs, 1200, 1300);
        Assert.False(trackEndedFired);

        engine.Seek(-500);
        Assert.Equal(0, engine.CurrentPositionMs);
        Assert.False(trackEndedFired);

        engine.Seek(engine.TotalDurationMs + 5000);
        Assert.Equal(engine.TotalDurationMs, engine.CurrentPositionMs);
        Assert.False(trackEndedFired);
    }

    [Fact]
    public void Volume_ValidatesRangeAndUpdatesValue()
    {
        using var engine = new NAudioEngine();

        engine.Volume = 0.0f;
        Assert.Equal(0.0f, engine.Volume);

        engine.Volume = 0.65f;
        Assert.Equal(0.65f, engine.Volume);

        engine.Volume = 1.0f;
        Assert.Equal(1.0f, engine.Volume);

        Assert.Throws<ArgumentOutOfRangeException>(() => engine.Volume = -0.1f);
        Assert.Throws<ArgumentOutOfRangeException>(() => engine.Volume = 1.1f);
        Assert.Throws<ArgumentOutOfRangeException>(() => engine.Volume = float.NaN);
    }

    [Fact]
    public void GetOutputDevices_ReturnsListWithoutThrowing()
    {
        using var engine = new NAudioEngine();
        var devices = engine.GetOutputDevices();

        Assert.NotNull(devices);
        // Em ambientes sem placa de som ativa, pode retornar lista vazia sem lançar exceção
        foreach (var device in devices)
        {
            Assert.False(string.IsNullOrWhiteSpace(device.DeviceId));
            Assert.False(string.IsNullOrWhiteSpace(device.Name));
        }
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }
}
