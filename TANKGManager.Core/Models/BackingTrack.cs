namespace TANKGManager.Core.Models;

/// <summary>
/// Qual áudio o usuário prefere ouvir numa música que tem backing track.
/// </summary>
public enum AudioSourceMode
{
    /// <summary>A música original da biblioteca.</summary>
    Original = 0,

    /// <summary>A backing track vinculada (ex.: versão "sem guitarra" baixada do YouTube).</summary>
    Backing = 1
}

/// <summary>
/// Arquivo de áudio vinculado a uma música da biblioteca (ex.: versão "sem guitarra").
///
/// Regra de tempo: a interface, o MIDI e a linha do tempo enxergam SEMPRE o tempo da música
/// original. A backing toca em (tempo original + <see cref="OffsetMs"/>). Offset positivo: a
/// backing é tocada "adiantada" (pula o começo dela); negativo: ela entra depois do início.
///
/// Por enquanto o app usa uma backing por música, mas o banco aceita várias.
/// O arquivo no disco nunca é apagado pelo app.
/// </summary>
public sealed class BackingTrack
{
    /// <summary>Maior deslocamento aceito, para os dois lados (10 minutos).</summary>
    public const long MaxAbsOffsetMs = 10 * 60 * 1000;

    public const float MinVolume = 0f;
    /// <summary>Até 150%: dá para reforçar uma backing que veio mais baixa que a mix original.</summary>
    public const float MaxVolume = 1.5f;
    public const float DefaultVolume = 1f;

    public Guid Id { get; }
    public Guid TrackId { get; }
    public string FilePath { get; }
    public long OffsetMs { get; }
    public float Volume { get; }
    public AudioSourceMode PreferredMode { get; }

    /// <summary>
    /// Verdadeiro quando o usuário trocou a chave Original/Backing nesta música: aí vale
    /// <see cref="PreferredMode"/>. Falso = segue a preferência geral (Configurações).
    /// </summary>
    public bool IsModeChosenByUser { get; }

    public bool IsOffline { get; }
    public DateTimeOffset AddedAt { get; }

    public BackingTrack(
        Guid id,
        Guid trackId,
        string filePath,
        long offsetMs,
        float volume,
        AudioSourceMode preferredMode,
        bool isOffline,
        DateTimeOffset addedAt,
        bool isModeChosenByUser = false)
    {
        if (id == Guid.Empty)
            throw new ArgumentException("O Id da backing track não pode ser vazio.", nameof(id));
        if (trackId == Guid.Empty)
            throw new ArgumentException("O Id da música não pode ser vazio.", nameof(trackId));
        if (string.IsNullOrWhiteSpace(filePath))
            throw new ArgumentException("O caminho do arquivo é obrigatório.", nameof(filePath));
        if (offsetMs is < -MaxAbsOffsetMs or > MaxAbsOffsetMs)
            throw new ArgumentOutOfRangeException(nameof(offsetMs), $"O offset deve estar entre -{MaxAbsOffsetMs} e {MaxAbsOffsetMs} ms.");
        if (float.IsNaN(volume) || volume is < MinVolume or > MaxVolume)
            throw new ArgumentOutOfRangeException(nameof(volume), "O volume deve estar entre 0 e 1,5.");
        if (!Enum.IsDefined(preferredMode))
            throw new ArgumentOutOfRangeException(nameof(preferredMode), "Modo de áudio inválido.");

        Id = id;
        TrackId = trackId;
        FilePath = filePath.Trim();
        OffsetMs = offsetMs;
        Volume = volume;
        PreferredMode = preferredMode;
        IsModeChosenByUser = isModeChosenByUser;
        IsOffline = isOffline;
        AddedAt = addedAt;
    }

    /// <summary>
    /// Cria um vínculo novo com os valores padrão: sem offset, volume cheio e sem escolha própria
    /// de Original/Backing (segue a preferência geral; <see cref="AudioSourceMode.Backing"/> por padrão).
    /// </summary>
    public static BackingTrack CreateNew(Guid trackId, string filePath, DateTimeOffset addedAt) =>
        new(Guid.NewGuid(), trackId, filePath, offsetMs: 0, DefaultVolume, AudioSourceMode.Backing, isOffline: false, addedAt);

    public BackingTrack WithOffset(long offsetMs) =>
        new(Id, TrackId, FilePath, offsetMs, Volume, PreferredMode, IsOffline, AddedAt, IsModeChosenByUser);

    public BackingTrack WithVolume(float volume) =>
        new(Id, TrackId, FilePath, OffsetMs, volume, PreferredMode, IsOffline, AddedAt, IsModeChosenByUser);

    /// <summary>O usuário escolheu Original/Backing nesta música: a escolha passa a valer só para ela.</summary>
    public BackingTrack WithPreferredMode(AudioSourceMode mode) =>
        new(Id, TrackId, FilePath, OffsetMs, Volume, mode, IsOffline, AddedAt, isModeChosenByUser: true);

    public BackingTrack WithOffline(bool isOffline) =>
        new(Id, TrackId, FilePath, OffsetMs, Volume, PreferredMode, isOffline, AddedAt, IsModeChosenByUser);

    /// <summary>Troca o arquivo (relocalizar ou trocar a backing), mantendo offset, volume e modo.</summary>
    public BackingTrack WithFilePath(string filePath) =>
        new(Id, TrackId, filePath, OffsetMs, Volume, PreferredMode, isOffline: false, AddedAt, IsModeChosenByUser);

    /// <summary>Modo com que a música começa: a escolha dela, se houver; senão, a preferência geral.</summary>
    public AudioSourceMode EffectiveMode(AudioSourceMode defaultMode) =>
        IsModeChosenByUser ? PreferredMode : defaultMode;

    /// <summary>
    /// Cópia para tocar: <see cref="PreferredMode"/> já resolvido com a preferência geral,
    /// sem marcar como escolha do usuário.
    /// </summary>
    public BackingTrack ForPlayback(AudioSourceMode defaultMode) =>
        new(Id, TrackId, FilePath, OffsetMs, Volume, EffectiveMode(defaultMode), IsOffline, AddedAt, IsModeChosenByUser);
}
