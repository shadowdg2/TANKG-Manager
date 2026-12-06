using TANKGManager.Core.Models;

namespace TANKGManager.Tests.Library;

public sealed class LibraryOrganizerTests
{
    private static Track MakeTrack(string title, string artist, string album, int? trackNumber)
    {
        var id = Guid.NewGuid();
        return new Track(
            id,
            $@"C:\Music\{id:N}.mp3",
            $"hash-{id:N}",
            title,
            artist,
            album,
            trackNumber,
            180_000,
            false,
            DateTimeOffset.UtcNow);
    }

    [Fact]
    public void GroupByArtistAndAlbum_SortsArtistsAlbumsAndTracksCorrectly()
    {
        var tracks = new[]
        {
            MakeTrack("Bonus Track", "Iron Maiden", "Powerslave", null),
            MakeTrack("2 Minutes to Midnight", "Iron Maiden", "Powerslave", 2),
            MakeTrack("Aces High", "Iron Maiden", "Powerslave", 1),
            MakeTrack("Back in Black", "AC/DC", "Back in Black", 6),
            MakeTrack("Hells Bells", "AC/DC", "Back in Black", 1),
            MakeTrack("The Trooper", "Iron Maiden", "Piece of Mind", 5)
        };

        var grouped = LibraryOrganizer.GroupByArtistAndAlbum(tracks);

        Assert.Equal(2, grouped.Count);
        Assert.Equal("AC/DC", grouped[0].Artist);
        Assert.Equal("Iron Maiden", grouped[1].Artist);

        Assert.Single(grouped[0].Albums);
        Assert.Equal(["Hells Bells", "Back in Black"], grouped[0].Albums[0].Tracks.Select(t => t.Title).ToArray());

        Assert.Equal(2, grouped[1].Albums.Count);
        Assert.Equal("Piece of Mind", grouped[1].Albums[0].Album);
        Assert.Equal("Powerslave", grouped[1].Albums[1].Album);
        Assert.Equal(
            ["Aces High", "2 Minutes to Midnight", "Bonus Track"],
            grouped[1].Albums[1].Tracks.Select(t => t.Title).ToArray());
    }
}
