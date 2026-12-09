using TANKGManager.Core.Localization;

namespace TANKGManager.Core.Models;

/// <summary>
/// Representa uma faixa musical cadastrada na biblioteca local.
/// </summary>
public sealed class Track
{
    public Guid Id { get; }
    public string FilePath { get; }
    public string FileHash { get; }
    public string Title { get; }
    public string Artist { get; }
    public string Album { get; }
    public int? TrackNumber { get; }
    public long DurationMs { get; }
    public bool IsOffline { get; }
    public DateTimeOffset AddedAt { get; }

    /// <summary>Afinação da guitarra (ex.: "Drop D"); null = não definida.</summary>
    public string? Tuning { get; }

    /// <summary>Andamento em batidas por minuto (30–300, uma casa decimal); null = não definido.</summary>
    public double? Bpm { get; }

    /// <summary>Contagem antes do play nesta música: segue o geral, sempre ou nunca.</summary>
    public CountInMode CountInMode { get; }

    public Track(
        Guid id,
        string filePath,
        string fileHash,
        string title,
        string artist,
        string album,
        int? trackNumber,
        long durationMs,
        bool isOffline,
        DateTimeOffset addedAt,
        string? tuning = null,
        double? bpm = null,
        CountInMode countInMode = CountInMode.FollowGeneral)
    {
        if (id == Guid.Empty)
            throw new ArgumentException("O Id da música não pode ser vazio.", nameof(id));
        if (string.IsNullOrWhiteSpace(filePath))
            throw new ArgumentException("O caminho do arquivo é obrigatório.", nameof(filePath));
        if (string.IsNullOrWhiteSpace(fileHash))
            throw new ArgumentException("O hash do arquivo é obrigatório.", nameof(fileHash));
        if (string.IsNullOrWhiteSpace(title))
            throw new ArgumentException("O título da música é obrigatório.", nameof(title));
        if (trackNumber is <= 0)
            throw new ArgumentOutOfRangeException(nameof(trackNumber), "O número da faixa deve ser maior que zero.");
        if (durationMs < 0)
            throw new ArgumentOutOfRangeException(nameof(durationMs), "A duração não pode ser negativa.");

        Id = id;
        FilePath = filePath.Trim();
        FileHash = fileHash.Trim();
        Title = title.Trim();
        Artist = string.IsNullOrWhiteSpace(artist) ? Loc.T("Track_UnknownArtist") : artist.Trim();
        Album = string.IsNullOrWhiteSpace(album) ? Loc.T("Track_UnknownAlbum") : album.Trim();
        TrackNumber = trackNumber;
        DurationMs = durationMs;
        IsOffline = isOffline;
        AddedAt = addedAt;
        Tuning = GuitarTuning.Normalize(tuning);
        Bpm = CountIn.NormalizeBpm(bpm);
        CountInMode = Enum.IsDefined(countInMode) ? countInMode : CountInMode.FollowGeneral;
    }

    public Track WithTuning(string? tuning) =>
        new(Id, FilePath, FileHash, Title, Artist, Album, TrackNumber, DurationMs, IsOffline, AddedAt, tuning, Bpm, CountInMode);

    public Track WithBpm(double? bpm, CountInMode countInMode) =>
        new(Id, FilePath, FileHash, Title, Artist, Album, TrackNumber, DurationMs, IsOffline, AddedAt, Tuning, bpm, countInMode);
}
