namespace TANKGManager.Core.Models;

/// <summary>
/// Representa a associação ordenada entre uma Setlist e uma Track.
/// </summary>
public sealed class SetlistTrack
{
    public Guid SetlistId { get; }
    public Guid TrackId { get; }
    public int Position { get; }

    public SetlistTrack(Guid setlistId, Guid trackId, int position)
    {
        if (setlistId == Guid.Empty)
            throw new ArgumentException("O Id da setlist não pode ser vazio.", nameof(setlistId));
        if (trackId == Guid.Empty)
            throw new ArgumentException("O Id da música não pode ser vazio.", nameof(trackId));
        if (position < 0)
            throw new ArgumentOutOfRangeException(nameof(position), "A posição na setlist não pode ser negativa.");

        SetlistId = setlistId;
        TrackId = trackId;
        Position = position;
    }
}
