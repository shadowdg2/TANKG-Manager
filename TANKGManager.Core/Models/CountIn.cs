namespace TANKGManager.Core.Models;

/// <summary>Contagem antes do play, escolhida por música (botão direito → BPM...).</summary>
public enum CountInMode
{
    /// <summary>Segue a chave geral das Configurações.</summary>
    FollowGeneral = 0,

    /// <summary>Esta música sempre conta (mesmo com a chave geral desligada).</summary>
    Always = 1,

    /// <summary>Esta música nunca conta.</summary>
    Never = 2
}

/// <summary>Em que momento a música está começando a tocar.</summary>
public enum CountInTrigger
{
    /// <summary>Play numa música que começa do 00:00 (clique, duplo clique, próxima/anterior).</summary>
    Start = 0,

    /// <summary>A música anterior terminou e a próxima da fila (setlist, álbum...) começa sozinha.</summary>
    AutoAdvance = 1,

    /// <summary>Retomar uma música pausada no meio.</summary>
    Resume = 2
}

/// <summary>
/// Opções gerais da contagem (Configurações): a chave geral e os três momentos em que ela vale.
/// </summary>
public sealed record CountInOptions(
    bool Enabled = false,
    bool OnStart = true,
    bool OnAutoAdvance = true,
    bool OnResume = true)
{
    public static CountInOptions Default { get; } = new();
}

/// <summary>Regras da contagem de um compasso (8B), sem depender do áudio nem da interface.</summary>
public static class CountIn
{
    /// <summary>Compasso fixo 4/4: quatro cliques antes da música.</summary>
    public const int BeatsPerBar = 4;

    public const double MinBpm = 30;
    public const double MaxBpm = 300;

    /// <summary>BPM válido arredondado a uma casa decimal; fora de 30–300 (ou NaN) vira null.</summary>
    public static double? NormalizeBpm(double? bpm)
    {
        if (bpm is not { } value || !double.IsFinite(value)) return null;
        var rounded = Math.Round(value, 1, MidpointRounding.AwayFromZero);
        return rounded is >= MinBpm and <= MaxBpm ? rounded : null;
    }

    /// <summary>Duração de um compasso de <see cref="BeatsPerBar"/> tempos, em milissegundos.</summary>
    public static double BarDurationMs(double bpm) => BeatsPerBar * 60_000.0 / bpm;

    /// <summary>
    /// A música deve tocar a contagem neste momento? Precisa ter BPM; a escolha da música
    /// (Sempre / Nunca) vale mais que a chave geral; o momento precisa estar ligado nas Configurações.
    /// </summary>
    public static bool ShouldCountIn(CountInOptions options, double? trackBpm, CountInMode trackMode, CountInTrigger trigger)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (NormalizeBpm(trackBpm) is null) return false;

        var enabled = trackMode switch
        {
            CountInMode.Always => true,
            CountInMode.Never => false,
            _ => options.Enabled
        };
        if (!enabled) return false;

        return trigger switch
        {
            CountInTrigger.Start => options.OnStart,
            CountInTrigger.AutoAdvance => options.OnAutoAdvance,
            CountInTrigger.Resume => options.OnResume,
            _ => false
        };
    }
}
