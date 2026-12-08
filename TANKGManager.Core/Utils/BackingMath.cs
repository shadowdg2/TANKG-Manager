using TANKGManager.Core.Models;

namespace TANKGManager.Core.Utils;

/// <summary>
/// Quanto de cada parte do bloco de áudio vem da backing track.
/// <see cref="LeadingSilenceFrames"/>: silêncio antes de a backing começar (offset negativo).
/// <see cref="BackingFrames"/>: quadros a ler da backing (se ela acabar antes, o resto vira silêncio).
/// <see cref="TotalFrames"/>: quadros entregues ao mixer; nunca passa do fim da música original.
/// </summary>
public readonly record struct BackingReadPlan(int LeadingSilenceFrames, int BackingFrames)
{
    public int TotalFrames => LeadingSilenceFrames + BackingFrames;
}

/// <summary>
/// Cálculos de tempo e volume da backing track. Matemática pura, sem áudio.
///
/// Regra central: a interface, o MIDI e a linha do tempo usam SEMPRE o tempo da música original
/// ("linha do tempo"). A backing toca em (tempo original + offset):
/// - offset positivo: a backing está "atrasada" no arquivo (tem uma introdução maior), então
///   pulamos o começo dela;
/// - offset negativo: a backing começa depois do início da música; antes disso, silêncio.
/// A música original define o fim: se a backing for mais longa, é cortada; se for mais curta,
/// o final vira silêncio.
/// </summary>
public static class BackingMath
{
    /// <summary>Tempo da backing que corresponde a um tempo da música original.</summary>
    public static long BackingTimeMs(long originalMs, long offsetMs) => originalMs + offsetMs;

    /// <summary>Converte milissegundos em quadros (amostras por canal), arredondando.</summary>
    public static long MsToFrames(long ms, int sampleRate)
    {
        if (sampleRate <= 0)
            throw new ArgumentOutOfRangeException(nameof(sampleRate));

        return (long)Math.Round(ms * (double)sampleRate / 1000.0, MidpointRounding.AwayFromZero);
    }

    /// <summary>Converte quadros em milissegundos, arredondando.</summary>
    public static long FramesToMs(long frames, int sampleRate)
    {
        if (sampleRate <= 0)
            throw new ArgumentOutOfRangeException(nameof(sampleRate));

        return (long)Math.Round(frames * 1000.0 / sampleRate, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// Em que quadro da backing o leitor deve ficar quando a linha do tempo está em
    /// <paramref name="timelineFrame"/>. Nunca é negativo: com offset negativo o leitor
    /// espera no início enquanto o silêncio inicial é tocado.
    /// </summary>
    public static long BackingStartFrame(long timelineFrame, long offsetFrames) =>
        Math.Max(0, timelineFrame + offsetFrames);

    /// <summary>
    /// Divide um pedido de <paramref name="requestedFrames"/> quadros, a partir de
    /// <paramref name="timelineFrame"/>, em silêncio inicial + leitura da backing,
    /// sem ultrapassar o fim da música original (<paramref name="timelineLengthFrames"/>).
    /// </summary>
    public static BackingReadPlan PlanRead(long timelineFrame, long offsetFrames, long timelineLengthFrames, int requestedFrames)
    {
        if (requestedFrames < 0)
            throw new ArgumentOutOfRangeException(nameof(requestedFrames));

        var available = (int)Math.Clamp(timelineLengthFrames - timelineFrame, 0, requestedFrames);
        var backingFrame = timelineFrame + offsetFrames;
        var lead = backingFrame < 0 ? (int)Math.Min(-backingFrame, available) : 0;
        return new BackingReadPlan(lead, available - lead);
    }

    /// <summary>
    /// Ganho de cada canal. A chave "Original | Backing" só mexe nestes ganhos (troca instantânea,
    /// sem recarregar nada): o canal desligado continua sendo lido, então tudo fica alinhado.
    /// <paramref name="listenToBoth"/> liga os dois, para conferir o alinhamento de ouvido.
    /// </summary>
    public static (float Original, float Backing) ChannelGains(float masterVolume, float backingVolume, AudioSourceMode mode, bool listenToBoth)
    {
        var master = Math.Clamp(masterVolume, 0f, 1f);
        var backing = master * Math.Clamp(backingVolume, BackingTrack.MinVolume, BackingTrack.MaxVolume);

        if (listenToBoth)
            return (master, backing);

        return mode == AudioSourceMode.Backing ? (0f, backing) : (master, 0f);
    }
}
