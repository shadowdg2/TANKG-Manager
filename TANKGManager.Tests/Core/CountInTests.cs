using Moq;
using TANKGManager.Core.Models;
using TANKGManager.Core.Services;
using TANKGManager.Core.ViewModels;
using TANKGManager.Infrastructure.Audio;
using NAudio.Wave;
using PlaybackState = TANKGManager.Core.Models.PlaybackState;

namespace TANKGManager.Tests.Core;

/// <summary>Etapa 8B: regras da contagem, gerador de cliques, editor de BPM e gatilhos do player.</summary>
public sealed class CountInTests
{
    private static Track NewTrack(double? bpm = 120, CountInMode mode = CountInMode.FollowGeneral, bool offline = false) =>
        new(Guid.NewGuid(), "p.wav", "h", "Song", "Band", "Album", 1, 200_000, offline, DateTimeOffset.UtcNow, bpm: bpm, countInMode: mode);

    // ---------- Regras ----------

    [Theory]
    [InlineData(120.0, 120.0)]
    [InlineData(128.46, 128.5)]
    [InlineData(30.0, 30.0)]
    [InlineData(300.0, 300.0)]
    [InlineData(29.9, null)]
    [InlineData(300.1, null)]
    [InlineData(double.NaN, null)]
    [InlineData(double.PositiveInfinity, null)]
    public void NormalizeBpm_RoundsAndRejectsOutOfRange(double input, double? expected)
    {
        Assert.Equal(expected, CountIn.NormalizeBpm(input));
        Assert.Null(CountIn.NormalizeBpm(null));
    }

    [Fact]
    public void Track_NormalizesBpm_AndWithBpmKeepsTheRest()
    {
        var track = NewTrack(bpm: 999);
        Assert.Null(track.Bpm);

        var updated = track.WithTuning("Drop D").WithBpm(97.04, CountInMode.Always);
        Assert.Equal(97.0, updated.Bpm);
        Assert.Equal(CountInMode.Always, updated.CountInMode);
        Assert.Equal("Drop D", updated.Tuning);
        Assert.Equal(97.0, updated.WithTuning("E Standard").Bpm); // afinação não apaga o BPM
    }

    [Fact]
    public void BarDuration_IsFourBeats()
    {
        Assert.Equal(2000, CountIn.BarDurationMs(120), 3);
        Assert.Equal(4000, CountIn.BarDurationMs(60), 3);
    }

    [Theory]
    // geral ligado, música segue o geral
    [InlineData(true, CountInMode.FollowGeneral, CountInTrigger.Start, true)]
    [InlineData(false, CountInMode.FollowGeneral, CountInTrigger.Start, false)]
    // por música manda sobre o geral
    [InlineData(false, CountInMode.Always, CountInTrigger.Start, true)]
    [InlineData(true, CountInMode.Never, CountInTrigger.Start, false)]
    public void ShouldCountIn_GeneralAndPerTrack(bool enabled, CountInMode mode, CountInTrigger trigger, bool expected)
    {
        var options = CountInOptions.Default with { Enabled = enabled };
        Assert.Equal(expected, CountIn.ShouldCountIn(options, 120, mode, trigger));
    }

    [Fact]
    public void ShouldCountIn_RespectsEachMomentAndNeedsBpm()
    {
        var all = new CountInOptions(Enabled: true);
        Assert.False(CountIn.ShouldCountIn(all, null, CountInMode.Always, CountInTrigger.Start)); // sem BPM, nunca

        var noStart = all with { OnStart = false };
        Assert.False(CountIn.ShouldCountIn(noStart, 120, CountInMode.Always, CountInTrigger.Start));
        Assert.True(CountIn.ShouldCountIn(noStart, 120, CountInMode.Always, CountInTrigger.AutoAdvance));

        Assert.False(CountIn.ShouldCountIn(all with { OnAutoAdvance = false }, 120, CountInMode.FollowGeneral, CountInTrigger.AutoAdvance));
        Assert.False(CountIn.ShouldCountIn(all with { OnResume = false }, 120, CountInMode.FollowGeneral, CountInTrigger.Resume));
        Assert.True(CountIn.ShouldCountIn(all, 120, CountInMode.FollowGeneral, CountInTrigger.Resume));
    }

    // ---------- Gerador de cliques ----------

    /// <summary>Fonte que conta quantas amostras foram lidas (para ver que a música não anda na contagem).</summary>
    private sealed class ConstantSource(float value, int rate = 8000, int channels = 2) : ISampleProvider
    {
        public long SamplesRead { get; private set; }
        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(rate, channels);
        public int Read(Span<float> buffer)
        {
            buffer.Fill(value);
            SamplesRead += buffer.Length;
            return buffer.Length;
        }
    }

    [Fact]
    public void Unarmed_PassesSamplesThroughUntouched()
    {
        var source = new ConstantSource(0.25f);
        var sut = new CountInSampleProvider(source);
        var buffer = new float[100];

        Assert.Equal(100, sut.Read(buffer));
        Assert.All(buffer, s => Assert.Equal(0.25f, s));
        Assert.False(sut.IsActive);
    }

    [Fact]
    public void Armed_PlaysOneBarOfClicksWithoutReadingTheSong_ThenSplicesTheSong()
    {
        var source = new ConstantSource(0.25f);
        var sut = new CountInSampleProvider(source);
        sut.Arm(bpm: 120, beats: 4, gain: 1f); // 4 × 0,5 s × 8000 Hz = 16000 quadros

        var bar = new float[16000 * 2];
        Assert.Equal(bar.Length, sut.Read(bar));
        Assert.Equal(0, source.SamplesRead); // a música não andou
        Assert.False(sut.IsActive);

        // Um clique em cada tempo; silêncio entre eles. O primeiro é mais forte (acento).
        float Peak(int beat) => bar.Skip(beat * 4000 * 2).Take(400 * 2).Max(Math.Abs);
        Assert.True(Peak(0) > Peak(1));
        Assert.All(new[] { 1, 2, 3 }, b => Assert.InRange(Peak(b), 0.05f, 1f));
        Assert.All(bar.Skip(2000 * 2).Take(1000 * 2), s => Assert.Equal(0f, s));
        for (var i = 0; i < bar.Length; i += 2) Assert.Equal(bar[i], bar[i + 1]); // mesmo som nos dois canais

        // Depois do compasso, a música.
        var after = new float[10];
        sut.Read(after);
        Assert.All(after, s => Assert.Equal(0.25f, s));
    }

    [Fact]
    public void CountInEndingMidBuffer_ContinuesWithTheSongInTheSameBuffer()
    {
        var source = new ConstantSource(0.5f);
        var sut = new CountInSampleProvider(source);
        sut.Arm(bpm: 240, beats: 1, gain: 1f); // 0,25 s = 2000 quadros

        var buffer = new float[3000 * 2];
        Assert.Equal(buffer.Length, sut.Read(buffer));
        Assert.Equal(1000 * 2, source.SamplesRead);
        Assert.Equal(0.5f, buffer[2000 * 2]);
        Assert.Equal(0f, buffer[1999 * 2]); // fim do tempo: clique já terminou
    }

    [Fact]
    public void Cancel_SkipsTheRestOfTheBar()
    {
        var source = new ConstantSource(0.5f);
        var sut = new CountInSampleProvider(source);
        sut.Arm(120, 4, 1f);
        sut.Read(new float[200]);
        Assert.True(sut.IsActive);

        sut.Cancel();
        var buffer = new float[10];
        sut.Read(buffer);
        Assert.All(buffer, s => Assert.Equal(0.5f, s));
        Assert.Throws<ArgumentOutOfRangeException>(() => sut.Arm(0, 4, 1f));
        Assert.Throws<ArgumentOutOfRangeException>(() => sut.Arm(120, 0, 1f));
    }

    // ---------- Editor de BPM ----------

    [Theory]
    [InlineData("128,5", 128.5)]
    [InlineData("128.5", 128.5)]
    [InlineData(" 90 ", 90.0)]
    [InlineData("12", null)]
    [InlineData("abc", null)]
    [InlineData("", null)]
    public void Editor_ParsesCommaOrDot(string text, double? expected) =>
        Assert.Equal(expected, BpmEditorViewModel.TryParse(text));

    [Fact]
    public void Editor_HalveDoubleClearAndValidity()
    {
        var sut = new BpmEditorViewModel(NewTrack(bpm: 140, mode: CountInMode.Never), detector: null);
        Assert.Equal(140.0, sut.ResultBpm);
        Assert.Equal(CountInMode.Never, sut.CountInMode);
        Assert.False(sut.CanDetect); // sem detector
        Assert.NotEmpty(sut.BarDurationDisplay);

        sut.HalveCommand.Execute(null);
        Assert.Equal(70.0, sut.ResultBpm);
        sut.DoubleCommand.Execute(null);
        sut.DoubleCommand.Execute(null);
        Assert.Equal(280.0, sut.ResultBpm);
        sut.DoubleCommand.Execute(null); // 560 passa do limite: avisa e não muda
        Assert.Equal(280.0, sut.ResultBpm);
        Assert.NotEmpty(sut.Message);

        sut.BpmText = "5000";
        Assert.False(sut.IsValid);
        Assert.False(sut.HalveCommand.CanExecute(null));

        sut.ClearCommand.Execute(null);
        Assert.True(sut.IsValid); // vazio = sem BPM
        Assert.Null(sut.ResultBpm);
    }

    [Fact]
    public async Task Editor_Detect_FillsTheFieldAndWarnsOnLowConfidence()
    {
        var detector = new Mock<IBpmDetectionService>();
        detector.Setup(d => d.DetectAsync("p.wav", It.IsAny<IProgress<double>?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new BpmDetectionResult(97.5, 0.1));
        var sut = new BpmEditorViewModel(NewTrack(bpm: null), detector.Object);
        Assert.True(sut.CanDetect);

        await sut.DetectAsync();

        Assert.Equal(97.5, sut.ResultBpm);
        Assert.False(sut.IsDetecting);
        Assert.Contains("97", sut.Message);

        detector.Setup(d => d.DetectAsync(It.IsAny<string>(), It.IsAny<IProgress<double>?>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("ruim"));
        await sut.DetectAsync();
        Assert.Equal(97.5, sut.ResultBpm); // erro não apaga o valor
        Assert.Contains("ruim", sut.Message);
    }

    [Fact]
    public void Editor_OfflineTrack_CannotDetect()
    {
        var sut = new BpmEditorViewModel(NewTrack(offline: true), new Mock<IBpmDetectionService>().Object);
        Assert.False(sut.CanDetect);
    }

    // ---------- Player: quando contar ----------

    private static (PlayerViewModel Player, Mock<IAudioEngine> Engine) CreatePlayer(CountInOptions options)
    {
        var engine = new Mock<IAudioEngine>();
        engine.Setup(e => e.TotalDurationMs).Returns(200_000);
        return (new PlayerViewModel(engine.Object) { CountInOptions = options }, engine);
    }

    [Fact]
    public async Task Player_StartWithBpm_CountsIn_WithoutBpm_PlaysDirectly()
    {
        var (player, engine) = CreatePlayer(new CountInOptions(Enabled: true));

        await player.PlayTrackAsync(NewTrack(bpm: 100));
        engine.Verify(e => e.PlayWithCountIn(100, CountIn.BeatsPerBar), Times.Once);
        engine.Verify(e => e.Play(), Times.Never);

        await player.PlayTrackAsync(NewTrack(bpm: null));
        engine.Verify(e => e.Play(), Times.Once);
    }

    [Fact]
    public async Task Player_GeneralOff_OnlyAlwaysTracksCountIn()
    {
        var (player, engine) = CreatePlayer(CountInOptions.Default); // desligada

        await player.PlayTrackAsync(NewTrack(bpm: 100));
        engine.Verify(e => e.PlayWithCountIn(It.IsAny<double>(), It.IsAny<int>()), Times.Never);

        await player.PlayTrackAsync(NewTrack(bpm: 90, mode: CountInMode.Always));
        engine.Verify(e => e.PlayWithCountIn(90, 4), Times.Once);
    }

    [Fact]
    public async Task Player_AutoAdvance_UsesItsOwnSwitch()
    {
        var (player, engine) = CreatePlayer(new CountInOptions(Enabled: true, OnAutoAdvance: false));
        var first = NewTrack(bpm: 100);
        var second = NewTrack(bpm: 110);
        await player.PlayTrackAsync(first, [first, second]);
        engine.Verify(e => e.PlayWithCountIn(100, 4), Times.Once);

        // A música acabou: a próxima entra sozinha, sem contagem (troca desligada).
        engine.Raise(e => e.TrackEnded += null, EventArgs.Empty);
        await Task.Delay(50);
        engine.Verify(e => e.LoadAsync(second), Times.Once);
        engine.Verify(e => e.PlayWithCountIn(110, It.IsAny<int>()), Times.Never);

        // O botão Próxima conta como início.
        var (player2, engine2) = CreatePlayer(new CountInOptions(Enabled: true, OnAutoAdvance: false));
        await player2.PlayTrackAsync(first, [first, second]);
        await player2.NextTrackAsync();
        engine2.Verify(e => e.PlayWithCountIn(110, 4), Times.Once);
    }

    [Fact]
    public async Task Player_ResumeFromPause_UsesTheResumeSwitch()
    {
        var (player, engine) = CreatePlayer(new CountInOptions(Enabled: true, OnStart: false));
        var state = PlaybackState.Stopped;
        engine.Setup(e => e.State).Returns(() => state);
        engine.Setup(e => e.Play()).Callback(() => state = PlaybackState.Playing);
        engine.Setup(e => e.PlayWithCountIn(It.IsAny<double>(), It.IsAny<int>())).Callback(() => state = PlaybackState.Playing);
        engine.Setup(e => e.Pause()).Callback(() => state = PlaybackState.Paused);

        await player.PlayTrackAsync(NewTrack(bpm: 100));
        engine.Verify(e => e.Play(), Times.Once); // início desligado

        await player.PlayPauseAsync(); // pausa
        engine.Setup(e => e.CurrentPositionMs).Returns(30_000);
        await player.PlayPauseAsync(); // retoma do meio
        engine.Verify(e => e.PlayWithCountIn(100, 4), Times.Once);
    }

    [Fact]
    public async Task Player_ClickSwitch_TogglesGeneralAndAnnounces_BpmDisplayFollowsOption()
    {
        var (player, engine) = CreatePlayer(CountInOptions.Default);
        var changes = new List<bool>();
        player.CountInEnabledChanged += (_, on) => changes.Add(on);

        player.IsCountInEnabled = true;
        Assert.True(player.CountInOptions.Enabled);
        Assert.Equal([true], changes);

        player.CountInOptions = CountInOptions.Default; // vindo das Configurações: não anuncia de volta
        Assert.False(player.IsCountInEnabled);
        Assert.Single(changes);

        await player.PlayTrackAsync(NewTrack(bpm: 128.5));
        Assert.Contains("BPM", player.CurrentBpmDisplay);
        player.ShowBpm = false;
        Assert.Equal(string.Empty, player.CurrentBpmDisplay);
        Assert.Equal(string.Empty, new TrackItemViewModel(NewTrack(bpm: null)).BpmDisplay);
        Assert.Contains("BPM", new TrackItemViewModel(NewTrack(bpm: 90)).BpmDisplay);
    }
}
