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
    private bool _hasBacking;
    private bool _isBackingOffline;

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

    /// <summary>A música tem backing track vinculada (selo "BT").</summary>
    public bool HasBacking
    {
        get => _hasBacking;
        set
        {
            if (SetProperty(ref _hasBacking, value))
                OnPropertyChanged(nameof(BackingToolTip));
        }
    }

    /// <summary>O arquivo da backing sumiu do disco (selo "BT" em vermelho).</summary>
    public bool IsBackingOffline
    {
        get => _isBackingOffline;
        set
        {
            if (SetProperty(ref _isBackingOffline, value))
                OnPropertyChanged(nameof(BackingToolTip));
        }
    }

    public string BackingToolTip => IsBackingOffline ? Loc.T("Tip_BackingBadgeOffline") : Loc.T("Tip_BackingBadge");

    /// <summary>Afinação da guitarra (selo na linha); null = não definida.</summary>
    public string? Tuning => Track.Tuning;
    public bool HasTuning => Track.Tuning is not null;

    /// <summary>Atualiza o selo "BT" a partir da backing da música (null = sem backing).</summary>
    public void ApplyBacking(BackingTrack? backing)
    {
        HasBacking = backing is not null;
        IsBackingOffline = backing?.IsOffline == true;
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
        BpmDisplay = track.Bpm is { } bpm ? PlayerViewModel.FormatBpmLabel(bpm) : string.Empty;
        IsOffline = track.IsOffline;
    }

    /// <summary>"120 BPM" ao lado da duração (vazio se a música não tem BPM).</summary>
    public string BpmDisplay { get; }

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
        _tuningSummary = GuitarTuning.Summarize(group.Tracks.Select(t => t.Tuning));
    }

    private TuningSummary _tuningSummary;

    /// <summary>
    /// Afinação do álbum, calculada a partir de TODAS as músicas dele (mesmo com filtro ativo):
    /// uma só, "Variável" ou nenhuma.
    /// </summary>
    public TuningSummary TuningSummary
    {
        get => _tuningSummary;
        set
        {
            if (!SetProperty(ref _tuningSummary, value)) return;
            OnPropertyChanged(nameof(TuningDisplay));
            OnPropertyChanged(nameof(HasTuningDisplay));
        }
    }

    public string TuningDisplay => TuningSummary.Kind switch
    {
        TuningSummaryKind.Single => TuningSummary.Tuning!,
        TuningSummaryKind.Variable => Loc.T("Tuning_Variable"),
        _ => string.Empty
    };

    public bool HasTuningDisplay => TuningSummary.Kind != TuningSummaryKind.None;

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

public sealed class SetlistItemViewModel : ViewModelBase
{
    private AudioSourceMode? _backingStartMode;
    private AudioSourceMode _defaultBackingStartMode;
    private string? _presetMapName;

    public Guid Id { get; }
    public string Name { get; }
    public DateTimeOffset CreatedAt { get; }

    public SetlistItemViewModel(Setlist setlist, AudioSourceMode defaultBackingStartMode = AudioSourceMode.Backing)
    {
        ArgumentNullException.ThrowIfNull(setlist);
        Id = setlist.Id;
        Name = setlist.Name;
        CreatedAt = setlist.CreatedAt;
        _backingStartMode = setlist.BackingStartMode;
        _defaultBackingStartMode = defaultBackingStartMode;
        _presetMapName = setlist.PresetMapName;
    }

    /// <summary>Mapa de presets pedido pela setlist (nulo = cada música usa o seu).</summary>
    public string? PresetMapName
    {
        get => _presetMapName;
        set => SetProperty(ref _presetMapName, value);
    }

    /// <summary>Escolha própria da setlist (nula = segue as Configurações).</summary>
    public AudioSourceMode? BackingStartMode
    {
        get => _backingStartMode;
        set
        {
            if (SetProperty(ref _backingStartMode, value))
                RaiseEffectiveChanged();
        }
    }

    /// <summary>Opção geral das Configurações, usada quando a setlist não tem escolha própria.</summary>
    public AudioSourceMode DefaultBackingStartMode
    {
        get => _defaultBackingStartMode;
        set
        {
            if (SetProperty(ref _defaultBackingStartMode, value))
                RaiseEffectiveChanged();
        }
    }

    public AudioSourceMode EffectiveBackingStartMode => BackingStartMode ?? DefaultBackingStartMode;

    /// <summary>Marcas do menu de botão direito.</summary>
    public bool StartsOnBacking => EffectiveBackingStartMode == AudioSourceMode.Backing;
    public bool StartsOnOriginal => EffectiveBackingStartMode == AudioSourceMode.Original;

    private void RaiseEffectiveChanged()
    {
        OnPropertyChanged(nameof(EffectiveBackingStartMode));
        OnPropertyChanged(nameof(StartsOnBacking));
        OnPropertyChanged(nameof(StartsOnOriginal));
    }
}

public enum TuningFilterKind
{
    All = 0,
    None = 1,
    Tuning = 2
}

/// <summary>Opção do filtro de afinação da biblioteca.</summary>
public sealed record TuningFilterOption(TuningFilterKind Kind, string? Tuning, string DisplayName)
{
    public bool Matches(TuningFilterOption other) =>
        Kind == other.Kind && (Kind != TuningFilterKind.Tuning || GuitarTuning.AreSame(Tuning, other.Tuning));
}
