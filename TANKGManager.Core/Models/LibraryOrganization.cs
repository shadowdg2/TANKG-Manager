namespace TANKGManager.Core.Models;

/// <summary>
/// Agrupamento de faixas pertencentes a um mesmo álbum de um artista.
/// </summary>
public sealed record AlbumGroup(
    string Album,
    string Artist,
    IReadOnlyList<Track> Tracks);

/// <summary>
/// Agrupamento de álbuns pertencentes a um mesmo artista.
/// </summary>
public sealed record ArtistGroup(
    string Artist,
    IReadOnlyList<AlbumGroup> Albums);

/// <summary>
/// Organiza faixas da biblioteca por Artista e Álbum, ordenando por número da faixa e título.
/// </summary>
public static class LibraryOrganizer
{
    public static IReadOnlyList<ArtistGroup> GroupByArtistAndAlbum(IEnumerable<Track> tracks)
    {
        ArgumentNullException.ThrowIfNull(tracks);

        return tracks
            .GroupBy(t => t.Artist, StringComparer.CurrentCultureIgnoreCase)
            .OrderBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase)
            .Select(artistGroup =>
            {
                var artistName = artistGroup.First().Artist;
                var albums = artistGroup
                    .GroupBy(t => t.Album, StringComparer.CurrentCultureIgnoreCase)
                    .OrderBy(a => a.Key, StringComparer.CurrentCultureIgnoreCase)
                    .Select(albumGroup =>
                    {
                        var albumName = albumGroup.First().Album;
                        var orderedTracks = albumGroup
                            .OrderBy(t => t.TrackNumber ?? int.MaxValue)
                            .ThenBy(t => t.Title, StringComparer.CurrentCultureIgnoreCase)
                            .ToList();

                        return new AlbumGroup(albumName, artistName, orderedTracks);
                    })
                    .ToList();

                return new ArtistGroup(artistName, albums);
            })
            .ToList();
    }

    /// <summary>
    /// Lista plana de álbuns (estilo biblioteca do Spotify), ordenada por nome do álbum e depois artista.
    /// Álbuns homônimos de artistas diferentes permanecem separados.
    /// </summary>
    public static IReadOnlyList<AlbumGroup> GroupByAlbum(IEnumerable<Track> tracks)
    {
        ArgumentNullException.ThrowIfNull(tracks);

        return GroupByArtistAndAlbum(tracks)
            .SelectMany(artist => artist.Albums)
            .OrderBy(a => a.Album, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(a => a.Artist, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }
}
