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

    [Fact]
    public async Task AttachBacking_RequiresTheSameLoadedTrack()
    {
        var wav = Path.Combine(_tempDir, "song.wav");
        var bt = Path.Combine(_tempDir, "bt.wav");
        TestWavGenerator.CreateSilentWav(wav, durationMs: 1000);
        TestWavGenerator.CreateSilentWav(bt, durationMs: 1000);

        using var engine = new NAudioEngine();
        var song = CreateTrack(wav);

        // Nada carregado.
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => engine.AttachBackingAsync(BackingTrack.CreateNew(song.Id, bt, DateTimeOffset.UtcNow)));

        await engine.LoadAsync(song);

        // Backing de outra música.
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => engine.AttachBackingAsync(BackingTrack.CreateNew(Guid.NewGuid(), bt, DateTimeOffset.UtcNow)));
        Assert.False(engine.HasBacking);
    }

    [Fact]
    public async Task AttachBacking_RejectsMissingOfflineAndUnsupportedFiles()
    {
        var wav = Path.Combine(_tempDir, "song.wav");
        var webm = Path.Combine(_tempDir, "bt.webm");
        var txt = Path.Combine(_tempDir, "bt.txt");
        var bt = Path.Combine(_tempDir, "bt.wav");
        TestWavGenerator.CreateSilentWav(wav, durationMs: 500);
        TestWavGenerator.CreateSilentWav(bt, durationMs: 500);
        File.WriteAllText(webm, "x");
        File.WriteAllText(txt, "x");

        using var engine = new NAudioEngine();
        var song = CreateTrack(wav);
        await engine.LoadAsync(song);

        await Assert.ThrowsAsync<AudioFileAccessException>(
            () => engine.AttachBackingAsync(BackingTrack.CreateNew(song.Id, Path.Combine(_tempDir, "nope.mp3"), DateTimeOffset.UtcNow)));
        await Assert.ThrowsAsync<AudioFileAccessException>(
            () => engine.AttachBackingAsync(BackingTrack.CreateNew(song.Id, bt, DateTimeOffset.UtcNow).WithOffline(true)));
        await Assert.ThrowsAsync<UnsupportedAudioFormatException>(
            () => engine.AttachBackingAsync(BackingTrack.CreateNew(song.Id, webm, DateTimeOffset.UtcNow)));
        await Assert.ThrowsAsync<UnsupportedAudioFormatException>(
            () => engine.AttachBackingAsync(BackingTrack.CreateNew(song.Id, txt, DateTimeOffset.UtcNow)));
        Assert.False(engine.HasBacking);
    }

    [Fact]
    public async Task AttachBacking_UsesSavedSettings_AndClockStaysOnTheOriginal()
    {
        var wav = Path.Combine(_tempDir, "song_2s.wav");
        var longBt = Path.Combine(_tempDir, "bt_5s.wav");
        TestWavGenerator.CreateSilentWav(wav, durationMs: 2000);
        TestWavGenerator.CreateSilentWav(longBt, durationMs: 5000, sampleRate: 44_100); // outra taxa e mais longa

        using var engine = new NAudioEngine();
        var song = CreateTrack(wav);
        await engine.LoadAsync(song);
        engine.Seek(800);

        var backing = new BackingTrack(Guid.NewGuid(), song.Id, longBt, offsetMs: -1_500, volume: 0.7f,
            AudioSourceMode.Original, isOffline: false, DateTimeOffset.UtcNow);
        await engine.AttachBackingAsync(backing);

        Assert.True(engine.HasBacking);
        Assert.Equal(-1_500, engine.BackingOffsetMs);
        Assert.Equal(0.7f, engine.BackingVolume);
        Assert.Equal(AudioSourceMode.Original, engine.ActiveSource);

        // Duração e posição continuam sendo as da original (MIDI e timeline não mudam).
        Assert.InRange(engine.TotalDurationMs, 1950, 2050);
        Assert.InRange(engine.CurrentPositionMs, 750, 850);

        engine.Seek(1500);
        Assert.InRange(engine.CurrentPositionMs, 1450, 1550);
        engine.Seek(99_000);
        Assert.Equal(engine.TotalDurationMs, engine.CurrentPositionMs);

        // Ajustes ao vivo.
        engine.BackingOffsetMs = 250;
        engine.ActiveSource = AudioSourceMode.Backing;
        engine.ListenToBoth = true;
        engine.BackingVolume = 0.3f;
        Assert.Equal(250, engine.BackingOffsetMs);
        Assert.Throws<ArgumentOutOfRangeException>(() => engine.BackingOffsetMs = BackingTrack.MaxAbsOffsetMs + 1);
        engine.BackingVolume = 1.5f; // reforço de até 150%
        Assert.Equal(1.5f, engine.BackingVolume);
        Assert.Throws<ArgumentOutOfRangeException>(() => engine.BackingVolume = 1.51f);

        engine.Stop();
        Assert.Equal(0, engine.CurrentPositionMs);
        Assert.True(engine.HasBacking);

        engine.DetachBacking();
        Assert.False(engine.HasBacking);
        Assert.InRange(engine.TotalDurationMs, 1950, 2050);
    }

    [Fact]
    public async Task LoadingAnotherTrack_DropsTheBacking()
    {
        var wav1 = Path.Combine(_tempDir, "a.wav");
        var wav2 = Path.Combine(_tempDir, "b.wav");
        var bt = Path.Combine(_tempDir, "bt.wav");
        TestWavGenerator.CreateSilentWav(wav1, durationMs: 500);
        TestWavGenerator.CreateSilentWav(wav2, durationMs: 500);
        TestWavGenerator.CreateSilentWav(bt, durationMs: 500);

        using var engine = new NAudioEngine();
        var song = CreateTrack(wav1);
        await engine.LoadAsync(song);
        await engine.AttachBackingAsync(BackingTrack.CreateNew(song.Id, bt, DateTimeOffset.UtcNow));
        Assert.True(engine.HasBacking);

        await engine.LoadAsync(CreateTrack(wav2));
        Assert.False(engine.HasBacking);
        Assert.False(engine.ListenToBoth);
    }

    [Fact]
    public async Task AttachBacking_AcceptsM4a()
    {
        // Gera um .m4a (AAC) com o codificador do Windows. Sem ele (ex.: Windows "N"), o teste não se aplica.
        var wav = Path.Combine(_tempDir, "song.wav");
        var source = Path.Combine(_tempDir, "src44k.wav");
        var m4a = Path.Combine(_tempDir, "bt.m4a");
        TestWavGenerator.CreateSilentWav(wav, durationMs: 1000);
        TestWavGenerator.CreateSilentWav(source, durationMs: 1000, sampleRate: 44_100);

        try
        {
            NAudio.MediaFoundation.MediaFoundationApi.Startup();
            using var reader = new NAudio.Wave.WaveFileReader(source);
            NAudio.Wave.MediaFoundationEncoder.EncodeToAac(reader, m4a);
        }
        catch (Exception)
        {
            return; // codificador AAC indisponível nesta máquina
        }

        using var engine = new NAudioEngine();
        var song = CreateTrack(wav);
        await engine.LoadAsync(song);
        await engine.AttachBackingAsync(BackingTrack.CreateNew(song.Id, m4a, DateTimeOffset.UtcNow));

        Assert.True(engine.HasBacking);
        Assert.Equal(AudioSourceMode.Backing, engine.ActiveSource);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }
}
