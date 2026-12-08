using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using TANKGManager.Core.Exceptions;
using TANKGManager.Core.Localization;
using TANKGManager.Core.Utils;

namespace TANKGManager.Infrastructure.Audio;

/// <summary>
/// Canal da backing track no mixer, já no formato da música original e alinhado à linha do tempo.
///
/// - Converte canais (mono ↔ estéreo) e reamostra para a taxa da original (reamostrador WDL do NAudio).
/// - Conta a posição em quadros da LINHA DO TEMPO (a da original). Como o mixer pede sempre a mesma
///   quantidade aos dois canais, original e backing andam juntos, no mesmo relógio.
/// - Aplica o offset: silêncio no início (offset negativo), pula o começo (positivo), silêncio no
///   final se a backing for mais curta, e termina exatamente junto com a original se for mais longa.
/// </summary>
public sealed class AlignedBackingProvider : ISampleProvider, IDisposable
{
    private readonly object _lock = new();
    private readonly WaveStream _reader;
    private readonly ISampleProvider _readerSamples;
    private readonly int _channels;
    private ISampleProvider _chain;
    private long _timelineFrame;
    private long _offsetFrames;
    private bool _backingEnded;

    public WaveFormat WaveFormat { get; }

    /// <summary>Duração da música original, em quadros: o canal nunca passa disso.</summary>
    public long TimelineLengthFrames { get; }

    /// <param name="reader">Leitor da backing (ex.: <see cref="AudioFileReader"/>). Este objeto passa a ser o dono dele.</param>
    /// <param name="targetFormat">Formato do mixer (float, taxa e canais da música original).</param>
    public AlignedBackingProvider(WaveStream reader, WaveFormat targetFormat, long timelineLengthFrames, long offsetMs)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(targetFormat);
        if (targetFormat.Encoding != WaveFormatEncoding.IeeeFloat)
            throw new ArgumentException("O formato do mixer deve ser IEEE float.", nameof(targetFormat));

        _reader = reader;
        _readerSamples = reader as ISampleProvider ?? reader.ToSampleProvider();
        _channels = targetFormat.Channels;

        var sourceChannels = _readerSamples.WaveFormat.Channels;
        if (sourceChannels != _channels && !(sourceChannels is 1 or 2 && _channels is 1 or 2))
            throw new UnsupportedAudioFormatException(Loc.T("Audio_BackingChannels", _channels, sourceChannels));

        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(targetFormat.SampleRate, _channels);
        TimelineLengthFrames = Math.Max(0, timelineLengthFrames);
        _offsetFrames = BackingMath.MsToFrames(offsetMs, WaveFormat.SampleRate);
        _chain = _readerSamples;
        RepositionLocked(0);
    }

    /// <summary>Posição atual na linha do tempo (quadros da original).</summary>
    public long TimelineFrame
    {
        get { lock (_lock) return _timelineFrame; }
    }

    /// <summary>Offset em ms. Mudar ao vivo reposiciona a backing sem mexer na original.</summary>
    public long OffsetMs
    {
        get { lock (_lock) return BackingMath.FramesToMs(_offsetFrames, WaveFormat.SampleRate); }
        set
        {
            lock (_lock)
            {
                _offsetFrames = BackingMath.MsToFrames(value, WaveFormat.SampleRate);
                RepositionLocked(_timelineFrame);
            }
        }
    }

    /// <summary>Volume do leitor (quando ele tem um, como o AudioFileReader).</summary>
    public float Volume
    {
        get => _reader is AudioFileReader afr ? afr.Volume : 1f;
        set
        {
            if (_reader is AudioFileReader afr) afr.Volume = value;
        }
    }

    /// <summary>Acompanha um seek da original: a backing vai para (tempo + offset).</summary>
    public void SeekTimeline(long timelineFrame)
    {
        lock (_lock) RepositionLocked(timelineFrame);
    }

    public int Read(Span<float> buffer)
    {
        lock (_lock)
        {
            var requestedFrames = buffer.Length / _channels;
            var plan = BackingMath.PlanRead(_timelineFrame, _offsetFrames, TimelineLengthFrames, requestedFrames);
            var total = plan.TotalFrames * _channels;

            var filled = plan.LeadingSilenceFrames * _channels;
            buffer[..filled].Clear();

            while (filled < total && !_backingEnded)
            {
                var read = _chain.Read(buffer[filled..total]);
                if (read <= 0)
                {
                    _backingEnded = true;
                    break;
                }
                filled += read;
            }

            buffer[filled..total].Clear(); // backing mais curta: silêncio até o fim da original
            _timelineFrame += plan.TotalFrames;
            return total;
        }
    }

    private void RepositionLocked(long timelineFrame)
    {
        _timelineFrame = Math.Clamp(timelineFrame, 0, TimelineLengthFrames);

        var startFrame = BackingMath.BackingStartFrame(_timelineFrame, _offsetFrames);
        var startTime = TimeSpan.FromSeconds(startFrame / (double)WaveFormat.SampleRate);

        if (startTime >= _reader.TotalTime)
        {
            _backingEnded = true;
        }
        else
        {
            _reader.CurrentTime = startTime;
            _backingEnded = false;
        }

        // Cadeia nova a cada reposicionamento: o reamostrador guarda amostras antigas internamente.
        _chain = BuildChain();
    }

    private ISampleProvider BuildChain()
    {
        var chain = _readerSamples;
        var sourceChannels = chain.WaveFormat.Channels;

        if (sourceChannels == 1 && _channels == 2)
            chain = new MonoToStereoSampleProvider(chain);
        else if (sourceChannels == 2 && _channels == 1)
            chain = new StereoToMonoSampleProvider(chain) { LeftVolume = 0.5f, RightVolume = 0.5f };

        if (chain.WaveFormat.SampleRate != WaveFormat.SampleRate)
            chain = new WdlResamplingSampleProvider(chain, WaveFormat.SampleRate);

        return chain;
    }

    public void Dispose() => _reader.Dispose();
}
