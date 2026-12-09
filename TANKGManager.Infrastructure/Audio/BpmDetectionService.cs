using TANKGManager.Core.Localization;
using TANKGManager.Core.Models;
using TANKGManager.Core.Services;

namespace TANKGManager.Infrastructure.Audio;

/// <summary>
/// Detector de BPM (8B). Reaproveita o processo do alinhamento automático (7E):
/// <list type="number">
/// <item>energia de 1 em 1 ms (<see cref="BackingAlignmentService.ReadEnergy"/>), suavizada;</item>
/// <item>envelope de ataques (<see cref="BackingAlignmentService.Onset"/>);</item>
/// <item>autocorrelação do envelope (FFT): os ataques se repetem a cada batida;</item>
/// <item>para cada andamento candidato (40–240 BPM, de 0,05 em 0,05), soma a autocorrelação em 1 a 8
/// batidas de distância (pente) e, com meio peso, nos contratempos (½, 1½, ...). Os contratempos
/// derrubam os candidatos 4:3 que os ritmos pontuados produzem (ex.: 95 lido como 127). Por fim aplica uma preferência suave por andamentos perto de 120 BPM,
/// que decide entre metade e dobro quando os dois explicam os ataques igualmente bem.</item>
/// </list>
/// </summary>
public sealed class BpmDetectionService : IBpmDetectionService
{
    public const double SearchMinBpm = 40;
    public const double SearchMaxBpm = 240;
    private const double BpmStep = 0.05;
    private const int CombBeats = 8;
    private const double OffbeatWeight = 0.5;
    private const double IntegerSnap = 0.2;

    /// <summary>Analisa no máximo este trecho (centro da música): basta para o andamento e é rápido.</summary>
    public const int MaxAnalysisMs = 180_000;

    /// <summary>Precisa de pelo menos alguns compassos para medir.</summary>
    public const int MinAnalysisMs = 8_000;

    public Task<BpmDetectionResult> DetectAsync(string filePath, IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        return Task.Run(() =>
        {
            var energy = BackingAlignmentService.ReadEnergy(filePath, p => progress?.Report(p * 0.85), cancellationToken);
            var result = AnalyzeEnergy(energy, cancellationToken)
                         ?? throw new InvalidOperationException(Loc.T("Err_BpmNotFound"));
            progress?.Report(1);
            return result;
        }, cancellationToken);
    }

    /// <summary>Energia de 1 ms → BPM (null se o trecho for curto demais ou sem pulsação).</summary>
    public static BpmDetectionResult? AnalyzeEnergy(float[] energy, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(energy);
        if (energy.Length < MinAnalysisMs) return null;

        // Trecho central (introduções e finais costumam ter pouca pulsação).
        var length = Math.Min(energy.Length, MaxAnalysisMs);
        var start = (energy.Length - length) / 2;
        var window = energy.AsSpan(start, length).ToArray();

        var onset = BackingAlignmentService.Onset(Smooth(window, 5));
        cancellationToken.ThrowIfCancellationRequested();

        var maxLag = (int)Math.Ceiling(CombBeats * 60_000.0 / SearchMinBpm) + 2;
        if (maxLag >= onset.Length) maxLag = onset.Length - 1;
        var full = BackingAlignmentService.CrossCorrelateFft(onset, onset, maxLag);
        var ac = new double[maxLag + 1];
        for (var lag = 0; lag <= maxLag; lag++) ac[lag] = full[lag + maxLag] / (onset.Length - lag);
        cancellationToken.ThrowIfCancellationRequested();

        // 1º passo: pente de batidas (1 a 8 batidas de distância) com preferência perto de 120 BPM.
        var count = (int)Math.Round((SearchMaxBpm - SearchMinBpm) / BpmStep) + 1;
        var scores = new double[count];
        for (var i = 0; i < count; i++)
            scores[i] = BeatComb(ac, SearchMinBpm + i * BpmStep) * TempoPreference(SearchMinBpm + i * BpmStep);

        var best = 0;
        for (var i = 1; i < count; i++) if (scores[i] > scores[best]) best = i;
        if (scores[best] <= 0) return null;

        // 2º passo: ritmos pontuados confundem o pente com andamentos na razão 3:4 / 4:3 (95 lido como 127).
        // Entre o vencedor e esses parentes, ganha quem também explica os contratempos.
        var combBest = best;
        var winner = best;
        var winnerScore = WithOffbeats(ac, SearchMinBpm + best * BpmStep);
        foreach (var ratio in new[] { 3.0 / 4, 4.0 / 3, 2.0 / 3, 3.0 / 2 })
        {
            var candidate = LocalPeak(scores, (SearchMinBpm + best * BpmStep) * ratio);
            if (candidate < 0) continue;
            var score = WithOffbeats(ac, SearchMinBpm + candidate * BpmStep);
            if (score > winnerScore) { winner = candidate; winnerScore = score; }
        }
        best = winner;

        // Gravações de estúdio quase sempre têm BPM inteiro; a medição desvia uns décimos.
        var raw = SearchMinBpm + best * BpmStep;
        var whole = Math.Round(raw);
        var bestBpm = CountIn.NormalizeBpm(Math.Abs(raw - whole) <= IntegerSnap ? whole : raw);
        if (bestBpm is null) return null;

        return new BpmDetectionResult(bestBpm.Value, Confidence(scores, combBest, SearchMinBpm + combBest * BpmStep));
    }

    /// <summary>Média da autocorrelação a 1..8 batidas de distância.</summary>
    private static double BeatComb(double[] ac, double bpm)
    {
        var beatMs = 60_000.0 / bpm;
        double sum = 0;
        for (var k = 1; k <= CombBeats; k++) sum += Interpolate(ac, k * beatMs);
        return sum / CombBeats;
    }

    /// <summary>Pente de batidas mais os contratempos (meio peso), com a preferência de andamento.</summary>
    private static double WithOffbeats(double[] ac, double bpm)
    {
        var beatMs = 60_000.0 / bpm;
        double offbeats = 0;
        for (var k = 1; k <= CombBeats; k++) offbeats += Interpolate(ac, (k - 0.5) * beatMs);
        return (BeatComb(ac, bpm) * CombBeats + OffbeatWeight * offbeats) / (CombBeats * (1 + OffbeatWeight)) * TempoPreference(bpm);
    }

    /// <summary>Melhor candidato a até 2% de <paramref name="bpm"/> (-1 se fora da faixa).</summary>
    private static int LocalPeak(double[] scores, double bpm)
    {
        if (bpm < SearchMinBpm || bpm > SearchMaxBpm) return -1;
        var from = Math.Max(0, (int)Math.Floor((bpm * 0.98 - SearchMinBpm) / BpmStep));
        var to = Math.Min(scores.Length - 1, (int)Math.Ceiling((bpm * 1.02 - SearchMinBpm) / BpmStep));
        var peak = from;
        for (var i = from; i <= to; i++) if (scores[i] > scores[peak]) peak = i;
        return peak;
    }

    /// <summary>Preferência suave (log-normal) por andamentos perto de 120 BPM.</summary>
    private static double TempoPreference(double bpm)
    {
        var octaves = Math.Log2(bpm / 120.0);
        return Math.Exp(-0.5 * octaves * octaves / (0.9 * 0.9));
    }

    /// <summary>
    /// Certeza (0 a 1): quanto o pico do pente supera o melhor andamento concorrente. Metade, dobro e
    /// os parentes 3:4 (já decididos pelos contratempos) não contam como concorrentes.
    /// </summary>
    private static double Confidence(double[] scores, int best, double bestBpm)
    {
        double rival = 0;
        for (var i = 0; i < scores.Length; i++)
        {
            var bpm = SearchMinBpm + i * BpmStep;
            if (IsSamePulse(bpm, bestBpm)) continue;
            rival = Math.Max(rival, scores[i]);
        }
        if (scores[best] <= 0) return 0;
        var margin = (scores[best] - rival) / scores[best];
        // margem de 25% ou mais é um vencedor claro
        return Math.Round(Math.Clamp(margin / 0.25, 0, 1), 3);
    }

    private static bool IsSamePulse(double bpm, double reference)
    {
        foreach (var factor in new[] { 0.5, 1.0, 2.0, 3.0 / 4, 4.0 / 3, 2.0 / 3, 3.0 / 2 })
            if (Math.Abs(bpm / (reference * factor) - 1) < 0.04) return true;
        return false;
    }

    private static double Interpolate(double[] values, double index)
    {
        var i = (int)Math.Floor(index);
        if (i < 0 || i + 1 >= values.Length) return 0;
        var t = index - i;
        return values[i] * (1 - t) + values[i + 1] * t;
    }

    private static float[] Smooth(float[] values, int width)
    {
        var result = new float[values.Length];
        double sum = 0;
        for (var i = 0; i < values.Length; i++)
        {
            sum += values[i];
            if (i >= width) sum -= values[i - width];
            result[i] = (float)(sum / Math.Min(i + 1, width));
        }
        return result;
    }
}
