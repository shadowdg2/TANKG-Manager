using NAudio.Wave;

namespace TANKGManager.Infrastructure.Audio;

/// <summary>
/// Contagem de um compasso antes da música (8B). Fica entre a música e a saída de áudio:
/// <list type="bullet">
/// <item>desarmado, só repassa o áudio sem tocar nas amostras (o bit-perfect continua valendo);</item>
/// <item>armado, entrega os cliques (gerados em código, sem arquivo) e NÃO lê a música enquanto isso.
/// Por isso a posição da música fica parada no ponto de partida: o relógio do player e do MIDI só
/// anda quando a música começa de fato, emendada no último clique sem nenhuma lacuna.</item>
/// </list>
/// </summary>
public sealed class CountInSampleProvider(ISampleProvider inner) : ISampleProvider
{
    /// <summary>Duração audível de cada clique.</summary>
    public const double ClickLengthSeconds = 0.035;

    /// <summary>Frequência do primeiro tempo (acentuado) e dos demais.</summary>
    public const double AccentFrequencyHz = 1600;
    public const double BeatFrequencyHz = 1000;

    /// <summary>Volume relativo dos tempos sem acento.</summary>
    public const float BeatLevel = 0.7f;

    private const double DecaySeconds = 0.008;

    private readonly object _gate = new();
    private long _framesPerBeat;
    private long _totalFrames;
    private long _elapsedFrames;
    private float _gain;

    public WaveFormat WaveFormat => inner.WaveFormat;

    /// <summary>A contagem ainda está tocando (ou esperando para tocar).</summary>
    public bool IsActive
    {
        get { lock (_gate) return _elapsedFrames < _totalFrames; }
    }

    /// <summary>Prepara <paramref name="beats"/> cliques no andamento <paramref name="bpm"/>.</summary>
    /// <param name="gain">Volume do clique acentuado (0..1), já com o volume geral do player.</param>
    public void Arm(double bpm, int beats, float gain)
    {
        if (!double.IsFinite(bpm) || bpm <= 0) throw new ArgumentOutOfRangeException(nameof(bpm));
        if (beats <= 0) throw new ArgumentOutOfRangeException(nameof(beats));

        lock (_gate)
        {
            _framesPerBeat = Math.Max(1, (long)Math.Round(WaveFormat.SampleRate * 60.0 / bpm));
            _totalFrames = _framesPerBeat * beats;
            _elapsedFrames = 0;
            _gain = Math.Clamp(gain, 0f, 1f);
        }
    }

    /// <summary>Interrompe a contagem: a próxima leitura já é da música.</summary>
    public void Cancel()
    {
        lock (_gate) _elapsedFrames = _totalFrames;
    }

    public int Read(Span<float> buffer)
    {
        var channels = WaveFormat.Channels;
        var written = 0;

        lock (_gate)
        {
            var remaining = _totalFrames - _elapsedFrames;
            if (remaining > 0)
            {
                var frames = (int)Math.Min(buffer.Length / channels, remaining);
                for (var f = 0; f < frames; f++)
                {
                    var sample = ClickSample(_elapsedFrames + f);
                    for (var c = 0; c < channels; c++)
                        buffer[f * channels + c] = sample;
                }
                _elapsedFrames += frames;
                written = frames * channels;
            }
        }

        if (written >= buffer.Length) return written;

        // Fim da contagem no meio do buffer: a música entra logo depois do último clique.
        return written + inner.Read(buffer[written..]);
    }

    /// <summary>Amostra do clique no quadro <paramref name="frame"/> da contagem (seno com decaimento rápido).</summary>
    private float ClickSample(long frame)
    {
        var beat = frame / _framesPerBeat;
        var t = (frame - beat * _framesPerBeat) / (double)WaveFormat.SampleRate;
        if (t >= ClickLengthSeconds) return 0f;

        var accent = beat == 0;
        var frequency = accent ? AccentFrequencyHz : BeatFrequencyHz;
        var level = accent ? 1f : BeatLevel;
        return (float)(_gain * level * Math.Exp(-t / DecaySeconds) * Math.Sin(2 * Math.PI * frequency * t));
    }
}
