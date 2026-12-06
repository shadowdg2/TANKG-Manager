using System.Collections.ObjectModel;
using TANKGManager.Core.Models;

namespace TANKGManager.Core.ViewModels;

public enum LibraryNavigationMode
{
    AllTracks = 0,
    ArtistsAndAlbums = 1,
    Setlist = 2
}

/// <summary>
/// Item de apresentação para uma faixa musical na interface.
/// </summary>
public sealed class TrackItemViewModel
{
    public Guid Id { get; }
    public string FilePath { get; }
    public string Title { get; }
    public string Artist { get; }
    public string Album { get; }
    public int? TrackNumber { get; }
    public string TrackNumberDisplay { get; }
    public string DurationDisplay { get; }
    public bool IsOffline { get; }
    public Track Track { get; }
    public string StatusBadge => IsOffline ? "MÍDIA OFFLINE" : "Disponível";

    public TrackItemViewModel(Track track)
    {
        ArgumentNullException.ThrowIfNull(track);

        Track = track;
        Id = track.Id;
        FilePath = track.FilePath;
        Title = track.Title;
        Artist = track.Artist;
        Album = track.Album;
        TrackNumber = track.TrackNumber;
        TrackNumberDisplay = track.TrackNumber?.ToString() ?? "-";
        DurationDisplay = FormatDuration(track.DurationMs);
        IsOffline = track.IsOffline;
    }

    public static string FormatDuration(long durationMs)
    {
        var ts = TimeSpan.FromMilliseconds(Math.Max(0, durationMs));
        return $"{(int)ts.TotalMinutes:00}:{ts.Seconds:00}";
    }
}

public sealed class AlbumGroupViewModel
{
    public string Album { get; }
    public string Artist { get; }
    public ObservableCollection<TrackItemViewModel> Tracks { get; }

    public AlbumGroupViewModel(AlbumGroup group)
    {
        Album = group.Album;
        Artist = group.Artist;
        Tracks = new ObservableCollection<TrackItemViewModel>(
            group.Tracks.Select(t => new TrackItemViewModel(t)));
    }
}

public sealed class ArtistGroupViewModel
{
    public string Artist { get; }
    public ObservableCollection<AlbumGroupViewModel> Albums { get; }

    public ArtistGroupViewModel(ArtistGroup group)
    {
        Artist = group.Artist;
        Albums = new ObservableCollection<AlbumGroupViewModel>(
            group.Albums.Select(a => new AlbumGroupViewModel(a)));
    }
}

public sealed class SetlistItemViewModel
{
    public Guid Id { get; }
    public string Name { get; }
    public DateTimeOffset CreatedAt { get; }

    public SetlistItemViewModel(Setlist setlist)
    {
        ArgumentNullException.ThrowIfNull(setlist);
        Id = setlist.Id;
        Name = setlist.Name;
        CreatedAt = setlist.CreatedAt;
    }
}
