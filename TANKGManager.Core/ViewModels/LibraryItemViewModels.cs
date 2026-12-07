using System.Collections.ObjectModel;
using TANKGManager.Core.Models;
using TANKGManager.Core.Localization;

namespace TANKGManager.Core.ViewModels;

public enum LibraryNavigationMode
{
    AllTracks = 0,
    Artists = 1,
    Setlist = 2,
    Albums = 3
}

/// <summary>
/// Item de apresentação para uma faixa musical na interface.
/// </summary>
public sealed class TrackItemViewModel : ViewModelBase
{
    private string? _albumArtPath;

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
    public string StatusBadge => IsOffline ? Loc.T("Badge_Offline") : Loc.T("Badge_Available");

    /// <summary>Caminho local da capa do álbum (null = sem capa / ainda carregando).</summary>
    public string? AlbumArtPath
    {
        get => _albumArtPath;
        set => SetProperty(ref _albumArtPath, value);
    }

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

public sealed class AlbumGroupViewModel : ViewModelBase
{
    private string? _albumArtPath;

    public string Album { get; }
    public string Artist { get; }
    public ObservableCollection<TrackItemViewModel> Tracks { get; }

    public string TrackCountDisplay => Tracks.Count == 1 ? Loc.T("Album_TrackCountOne") : Loc.T("Album_TrackCountMany", Tracks.Count);

    public string TotalDurationDisplay
    {
        get
        {
            var ts = TimeSpan.FromMilliseconds(Tracks.Sum(t => Math.Max(0, t.Track.DurationMs)));
            return ts.TotalHours >= 1
                ? $"{(int)ts.TotalHours} h {ts.Minutes} min"
                : $"{(int)ts.TotalMinutes} min {ts.Seconds:00} s";
        }
    }

    /// <summary>Capa do álbum: a primeira capa encontrada entre as faixas.</summary>
    public string? AlbumArtPath
    {
        get => _albumArtPath;
        private set => SetProperty(ref _albumArtPath, value);
    }

    public AlbumGroupViewModel(AlbumGroup group)
    {
        Album = group.Album;
        Artist = group.Artist;
        Tracks = new ObservableCollection<TrackItemViewModel>(
            group.Tracks.Select(t => new TrackItemViewModel(t)));
    }

    /// <summary>Aplica a capa conhecida de uma faixa a este álbum (se a faixa pertencer a ele).</summary>
    public void ApplyAlbumArt(Guid trackId, string? path)
    {
        foreach (var track in Tracks.Where(t => t.Id == trackId))
            track.AlbumArtPath = path;

        AlbumArtPath = Tracks.Select(t => t.AlbumArtPath).FirstOrDefault(p => p is not null);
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
