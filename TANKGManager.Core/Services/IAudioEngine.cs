using TANKGManager.Core.Models;

namespace TANKGManager.Core.Services;

/// <summary>
/// Contrato do motor de reprodução de áudio e relógio mestre (Master Clock).
/// </summary>
public interface IAudioEngine : IDisposable
{
    PlaybackState State { get; }
    long CurrentPositionMs { get; }
    long TotalDurationMs { get; }
    float Volume { get; set; }
    Guid? CurrentTrackId { get; }
    string? SelectedDeviceId { get; }

    /// <summary>
    /// Modo bit-perfect (WASAPI exclusivo, como no foobar2000): o app usa a placa de som com
    /// exclusividade e envia as amostras na taxa original do arquivo, sem o mixer do Windows.
    /// A troca vale imediatamente (a reprodução continua de onde estava).
    /// </summary>
    bool ExclusiveMode { get; set; }

    /// <summary>Descrição da saída atual, ex.: "Bit-perfect · 44,1 kHz · 16 bits". Nulo sem saída ativa.</summary>
    string? OutputDescription { get; }

    /// <summary>Verdadeiro quando a música carregada tem uma backing track mixada (modo "Mixado").</summary>
    bool HasBacking { get; }

    /// <summary>
    /// Chave "Original | Backing". Só muda o volume de cada canal (troca instantânea);
    /// os dois continuam sendo lidos juntos, no mesmo relógio. Sem backing, não tem efeito.
    /// </summary>
    AudioSourceMode ActiveSource { get; set; }

    /// <summary>Toca original e backing ao mesmo tempo, para conferir o alinhamento de ouvido.</summary>
    bool ListenToBoth { get; set; }

    /// <summary>
    /// Offset da backing em ms (pode ser negativo): ela toca em (tempo original + offset).
    /// A posição, a duração e o MIDI continuam no tempo da original. Muda ao vivo.
    /// </summary>
    long BackingOffsetMs { get; set; }

    /// <summary>Volume próprio da backing (0 a 1), aplicado junto com o volume geral.</summary>
    float BackingVolume { get; set; }

    /// <summary>
    /// Mixa uma backing track na música já carregada (a mesma de <see cref="CurrentTrackId"/>),
    /// usando offset, volume e modo preferido salvos nela. Mantém a posição e, se estava tocando,
    /// continua tocando. A saída passa para o modo "Mixado".
    /// </summary>
    Task AttachBackingAsync(BackingTrack backing);

    /// <summary>Tira a backing da mixagem; volta a tocar só a original (bit-perfect, se ativado).</summary>
    void DetachBacking();

    event EventHandler? TrackEnded;
    event EventHandler<string>? PlaybackError;

    IReadOnlyList<AudioOutputDevice> GetOutputDevices();
    void SelectOutputDevice(string? deviceId);
    Task LoadAsync(Track track);
    void Play();

    /// <summary>
    /// Toca depois de um compasso de cliques (8B). Durante a contagem a posição da música fica
    /// parada; ela começa emendada no último clique. Pausar, parar ou pular cancela a contagem.
    /// </summary>
    void PlayWithCountIn(double bpm, int beats);

    /// <summary>A contagem antes do play ainda está tocando.</summary>
    bool IsCountingIn { get; }
    void Pause();
    void Stop();
    void Seek(long positionMs);
}
