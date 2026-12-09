using System.Collections.ObjectModel;
using TANKGManager.Core.Exceptions;
using TANKGManager.Core.Models;
using TANKGManager.Core.Repositories;
using TANKGManager.Core.Services;
using TANKGManager.Core.Localization;

namespace TANKGManager.Core.ViewModels;

/// <summary>
/// ViewModel principal para gerenciamento da biblioteca musical e Setlists.
/// </summary>
public sealed class LibraryViewModel : ViewModelBase
{
    private readonly ITrackRepository _trackRepository;
    private readonly ISetlistRepository _setlistRepository;
    private readonly IPresetMapRepository? _presetMapRepository;
    private readonly ITrackImportService _trackImportService;
    private readonly ILibraryIntegrityService _integrityService;
    private readonly IUserInteractionService _interactionService;
    private readonly IAlbumArtService? _albumArtService;
    private readonly IBackingTrackService? _backingService;
    private readonly IBpmDetectionService? _bpmDetector;
    private readonly Dictionary<Guid, string?> _albumArtByTrack = [];
    private IReadOnlyDictionary<Guid, BackingTrack> _backingByTrack = new Dictionary<Guid, BackingTrack>();
    private AlbumGroupViewModel? _selectedAlbum;

    private readonly List<Track> _allTracks = [];
    private LibraryNavigationMode _navigationMode = LibraryNavigationMode.AllTracks;
    private SetlistItemViewModel? _selectedSetlist;
    private TrackItemViewModel? _selectedTrack;
    private string _statusMessage = Loc.T("Status_LibraryReady");
    private bool _isBusy;

    public ObservableCollection<TrackItemViewModel> DisplayedTracks { get; } = [];
    public ObservableCollection<ArtistGroupViewModel> ArtistGroups { get; } = [];
    public ObservableCollection<AlbumGroupViewModel> Albums { get; } = [];
    public ObservableCollection<SetlistItemViewModel> Setlists { get; } = [];

    /// <summary>
    /// Depois de uma troca de idioma: relê os textos montados no código (título da tela,
    /// "N músicas" dos álbuns, selo de mídia offline...).
    /// </summary>
    public void RefreshLocalizedText()
    {
        RefreshAllBindings();
        var albums = Albums.Concat(ArtistGroups.SelectMany(a => a.Albums));
        if (SelectedAlbum is not null) albums = albums.Append(SelectedAlbum);
        foreach (var album in albums)
        {
            album.RefreshAllBindings();
            foreach (var track in album.Tracks) track.RefreshAllBindings();
        }
        foreach (var track in DisplayedTracks) track.RefreshAllBindings();
        RebuildTuningFilterOptions(); // "Todas as afinações", "Sem afinação"
    }

    public PlayerViewModel PlayerViewModel { get; }

    public LibraryNavigationMode NavigationMode
    {
        get => _navigationMode;
        private set
        {
            if (SetProperty(ref _navigationMode, value))
            {
                if (value != LibraryNavigationMode.Albums)
                    SelectedAlbum = null;

                OnPropertyChanged(nameof(IsAllTracksSelected));
                OnPropertyChanged(nameof(IsArtistsSelected));
                OnPropertyChanged(nameof(IsAlbumsSelected));
                OnPropertyChanged(nameof(IsSetlistSelected));
                OnPropertyChanged(nameof(CurrentViewTitle));
                OnPropertyChanged(nameof(IsFlatTrackListVisible));
                OnPropertyChanged(nameof(IsAlbumGridVisible));
                OnPropertyChanged(nameof(IsAlbumDetailVisible));
                OnPropertyChanged(nameof(IsTuningFilterVisible));
            }
        }
    }

    public bool IsAllTracksSelected => NavigationMode == LibraryNavigationMode.AllTracks;
    public bool IsArtistsSelected => NavigationMode == LibraryNavigationMode.Artists;
    public bool IsAlbumsSelected => NavigationMode == LibraryNavigationMode.Albums;
    public bool IsSetlistSelected => NavigationMode == LibraryNavigationMode.Setlist;
    public bool IsFlatTrackListVisible => NavigationMode is LibraryNavigationMode.AllTracks or LibraryNavigationMode.Setlist;

    /// <summary>Grade de capas (Álbuns sem álbum aberto).</summary>
    public bool IsAlbumGridVisible => IsAlbumsSelected && SelectedAlbum is null;

    /// <summary>Página de um álbum aberto (capa + título + faixas).</summary>
    public bool IsAlbumDetailVisible => IsAlbumsSelected && SelectedAlbum is not null;

    /// <summary>Álbum aberto na visão Álbuns (null = mostrando a grade).</summary>
    public AlbumGroupViewModel? SelectedAlbum
    {
        get => _selectedAlbum;
        private set
        {
            if (SetProperty(ref _selectedAlbum, value))
            {
                OnPropertyChanged(nameof(IsAlbumGridVisible));
                OnPropertyChanged(nameof(IsAlbumDetailVisible));
                OnPropertyChanged(nameof(CurrentViewTitle));
            }
        }
    }

    public string CurrentViewTitle => NavigationMode switch
    {
        LibraryNavigationMode.AllTracks => Loc.T("Nav_AllSongs"),
        LibraryNavigationMode.Artists => Loc.T("Nav_Artists"),
        LibraryNavigationMode.Albums => Loc.T("Nav_Albums"),
        LibraryNavigationMode.Setlist => SelectedSetlist is not null ? Loc.T("Header_SetlistNamed", SelectedSetlist.Name) : Loc.T("Header_Setlist"),
        _ => Loc.T("Header_Library")
    };

    public SetlistItemViewModel? SelectedSetlist
    {
        get => _selectedSetlist;
        set
        {
            if (SetProperty(ref _selectedSetlist, value))
            {
                if (value is not null)
                {
                    NavigationMode = LibraryNavigationMode.Setlist;
                    _ = LoadSelectedSetlistTracksAsync();
                }

                RenameSetlistCommand.RaiseCanExecuteChanged();
                DeleteSetlistCommand.RaiseCanExecuteChanged();
                OnPropertyChanged(nameof(CurrentViewTitle));
            }
        }
    }

    public TrackItemViewModel? SelectedTrack
    {
        get => _selectedTrack;
        set => SetProperty(ref _selectedTrack, value);
    }

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set => SetProperty(ref _isBusy, value);
    }

    public RelayCommand SelectAllTracksCommand { get; }
    public RelayCommand SelectArtistsCommand { get; }
    public RelayCommand SelectAlbumsCommand { get; }
    public RelayCommand OpenAlbumCommand { get; }
    public RelayCommand BackToAlbumsCommand { get; }
    public RelayCommand PlayAlbumCommand { get; }
    public AsyncRelayCommand ImportTrackCommand { get; }
    public AsyncRelayCommand VerifyIntegrityCommand { get; }
    public AsyncRelayCommand RelinkTrackCommand { get; }
    public AsyncRelayCommand RemoveTrackFromLibraryCommand { get; }
    public AsyncRelayCommand AddTrackToSetlistCommand { get; }
    public AsyncRelayCommand CreateSetlistCommand { get; }
    public AsyncRelayCommand RenameSetlistCommand { get; }
    public AsyncRelayCommand DeleteSetlistCommand { get; }
    public AsyncRelayCommand MoveTrackUpInSetlistCommand { get; }
    public AsyncRelayCommand MoveTrackDownInSetlistCommand { get; }
    public AsyncRelayCommand RemoveTrackFromSetlistCommand { get; }
    public RelayCommand PlayTrackCommand { get; }

    /// <summary>Menu "Backing track...": vincular, trocar ou remover a backing da música.</summary>
    public AsyncRelayCommand ManageBackingTrackCommand { get; }

    /// <summary>Botão direito na música: "Afinação...".</summary>
    public AsyncRelayCommand SetTrackTuningCommand { get; }

    /// <summary>Botão direito na música: "BPM..." (andamento e contagem antes do play).</summary>
    public AsyncRelayCommand SetTrackBpmCommand { get; }

    /// <summary>Afinação do álbum inteiro (cartão do álbum, página do álbum e aba Artistas).</summary>
    public AsyncRelayCommand SetAlbumTuningCommand { get; }

    /// <summary>Opções do filtro de afinação: todas, sem afinação e as afinações usadas na biblioteca.</summary>
    public ObservableCollection<TuningFilterOption> TuningFilterOptions { get; } = [];

    private TuningFilterOption? _selectedTuningFilter;

    /// <summary>Filtro de afinação (Todas as músicas, Álbuns e Artistas; as setlists mostram tudo).</summary>
    public TuningFilterOption? SelectedTuningFilter
    {
        get => _selectedTuningFilter;
        set
        {
            if (value is null || !SetProperty(ref _selectedTuningFilter, value)) return;
            OnPropertyChanged(nameof(IsTuningFilterActive));
            ApplyTuningFilter();
        }
    }

    public bool IsTuningFilterActive => SelectedTuningFilter is { Kind: not TuningFilterKind.All };

    /// <summary>O filtro aparece fora das setlists (lá a ordem é arrastável e tudo fica visível).</summary>
    public bool IsTuningFilterVisible => NavigationMode != LibraryNavigationMode.Setlist;

    /// <summary>Botão direito na setlist: as backings dela começam em Backing / Original.</summary>
    public AsyncRelayCommand SetSetlistStartOnBackingCommand { get; }
    public AsyncRelayCommand SetSetlistStartOnOriginalCommand { get; }

    /// <summary>Botão direito na setlist → "Mapa de presets...": escolha opcional de um mapa pelo nome.</summary>
    public AsyncRelayCommand SetSetlistPresetMapCommand { get; }

    private double _albumZoom = AlbumGridLayout.DefaultZoom;

    /// <summary>Limites do slider de zoom da página de Álbuns.</summary>
    public double AlbumZoomMinimum => AlbumGridLayout.MinZoom;
    public double AlbumZoomMaximum => AlbumGridLayout.MaxZoom;

    /// <summary>
    /// Zoom da grade de álbuns (slider; 1 = tamanho original), salvo nas configurações. Ao mudar,
    /// a grade usa as medidas de <see cref="AlbumLayout"/> e <see cref="AlbumZoomChanged"/> avisa quem grava.
    /// </summary>
    public double AlbumZoom
    {
        get => _albumZoom;
        set
        {
            if (!SetAlbumZoomCore(value)) return;
            AlbumZoomChanged?.Invoke(this, _albumZoom);
        }
    }

    /// <summary>Zoom em porcentagem para a dica do slider (ex.: "80%").</summary>
    public string AlbumZoomDisplay => $"{Math.Round(AlbumZoom * 100):0}%";

    /// <summary>Medidas dos cartões da grade de álbuns no zoom atual.</summary>
    public AlbumGridLayout AlbumLayout => AlbumGridLayout.ForZoom(AlbumZoom);

    /// <summary>O usuário mexeu no slider de zoom (para gravar nas configurações).</summary>
    public event EventHandler<double>? AlbumZoomChanged;

    /// <summary>Define o zoom sem disparar <see cref="AlbumZoomChanged"/> (valor lido das configurações ao abrir).</summary>
    public void LoadAlbumZoom(double zoom) => SetAlbumZoomCore(zoom);

    private bool SetAlbumZoomCore(double zoom)
    {
        if (!SetProperty(ref _albumZoom, AlbumGridLayout.ClampZoom(zoom), nameof(AlbumZoom))) return false;
        OnPropertyChanged(nameof(AlbumLayout));
        OnPropertyChanged(nameof(AlbumZoomDisplay));
        return true;
    }

    private AudioSourceMode _defaultBackingMode = AudioSourceMode.Backing;
    private Guid? _playingSetlistId;

    /// <summary>
    /// Opção geral das Configurações (como começam as músicas com backing). Usada para marcar o
    /// menu das setlists que não têm escolha própria.
    /// </summary>
    public AudioSourceMode DefaultBackingMode
    {
        get => _defaultBackingMode;
        set
        {
            if (!SetProperty(ref _defaultBackingMode, value)) return;
            foreach (var setlist in Setlists)
                setlist.DefaultBackingStartMode = value;
        }
    }

    public LibraryViewModel(
        ITrackRepository trackRepository,
        ISetlistRepository setlistRepository,
        ITrackImportService trackImportService,
        ILibraryIntegrityService integrityService,
        IUserInteractionService interactionService,
        PlayerViewModel playerViewModel,
        IAlbumArtService? albumArtService = null,
        IBackingTrackService? backingService = null,
        IPresetMapRepository? presetMapRepository = null,
        IBpmDetectionService? bpmDetector = null)
    {
        _bpmDetector = bpmDetector;
        _presetMapRepository = presetMapRepository;
        _trackRepository = trackRepository ?? throw new ArgumentNullException(nameof(trackRepository));
        _setlistRepository = setlistRepository ?? throw new ArgumentNullException(nameof(setlistRepository));
        _trackImportService = trackImportService ?? throw new ArgumentNullException(nameof(trackImportService));
        _integrityService = integrityService ?? throw new ArgumentNullException(nameof(integrityService));
        _interactionService = interactionService ?? throw new ArgumentNullException(nameof(interactionService));
        PlayerViewModel = playerViewModel ?? throw new ArgumentNullException(nameof(playerViewModel));
        _albumArtService = albumArtService;
        _backingService = backingService;

        SelectAllTracksCommand = new RelayCommand(() =>
        {
            SelectedSetlist = null;
            NavigationMode = LibraryNavigationMode.AllTracks;
            RefreshDisplayedAllTracks();
        });

        SelectArtistsCommand = new RelayCommand(() =>
        {
            SelectedSetlist = null;
            NavigationMode = LibraryNavigationMode.Artists;
        });

        SelectAlbumsCommand = new RelayCommand(() =>
        {
            SelectedSetlist = null;
            NavigationMode = LibraryNavigationMode.Albums;
            SelectedAlbum = null; // clicar em "Álbuns" sempre volta para a grade
        });

        OpenAlbumCommand = new RelayCommand(p =>
        {
            if (p is AlbumGroupViewModel album) OpenAlbum(album);
        });

        BackToAlbumsCommand = new RelayCommand(() => SelectedAlbum = null);

        PlayAlbumCommand = new RelayCommand(p =>
        {
            var album = p as AlbumGroupViewModel ?? SelectedAlbum;
            var first = album?.Tracks.FirstOrDefault(t => !t.IsOffline);
            if (album is not null && first is not null)
            {
                _playingSetlistId = null;
                _ = PlayerViewModel.PlayTrackAsync(first.Track, album.Tracks.Select(t => t.Track));
            }
        });

        ImportTrackCommand = new AsyncRelayCommand(ImportTrackAsync);
        VerifyIntegrityCommand = new AsyncRelayCommand(VerifyIntegrityAsync);
        RelinkTrackCommand = new AsyncRelayCommand(p => RelinkTrackAsync(p as TrackItemViewModel));
        RemoveTrackFromLibraryCommand = new AsyncRelayCommand(p => RemoveTrackFromLibraryAsync(p as TrackItemViewModel));
        AddTrackToSetlistCommand = new AsyncRelayCommand(p => AddTrackToSetlistInteractiveAsync(p as TrackItemViewModel));
        CreateSetlistCommand = new AsyncRelayCommand(CreateSetlistAsync);
        // Sem parâmetro (botões da barra lateral) agem na setlist selecionada; com parâmetro
        // (botão direito), na setlist clicada.
        RenameSetlistCommand = new AsyncRelayCommand(p => RenameSelectedSetlistAsync(p as SetlistItemViewModel), p => p is SetlistItemViewModel || SelectedSetlist is not null);
        DeleteSetlistCommand = new AsyncRelayCommand(p => DeleteSelectedSetlistAsync(p as SetlistItemViewModel), p => p is SetlistItemViewModel || SelectedSetlist is not null);
        SetTrackTuningCommand = new AsyncRelayCommand(p => SetTrackTuningInteractiveAsync(p as TrackItemViewModel));
        SetAlbumTuningCommand = new AsyncRelayCommand(p => SetAlbumTuningInteractiveAsync(p as AlbumGroupViewModel ?? SelectedAlbum));
        SetTrackBpmCommand = new AsyncRelayCommand(p => SetTrackBpmInteractiveAsync(p as TrackItemViewModel));
        RebuildTuningFilterOptions();
        SetSetlistStartOnBackingCommand = new AsyncRelayCommand(p => SetSetlistBackingStartAsync(p as SetlistItemViewModel, AudioSourceMode.Backing));
        SetSetlistStartOnOriginalCommand = new AsyncRelayCommand(p => SetSetlistBackingStartAsync(p as SetlistItemViewModel, AudioSourceMode.Original));
        SetSetlistPresetMapCommand = new AsyncRelayCommand(p => SetSetlistPresetMapAsync(p as SetlistItemViewModel));
        MoveTrackUpInSetlistCommand = new AsyncRelayCommand(p => MoveTrackInSetlistAsync(p as TrackItemViewModel, -1));
        MoveTrackDownInSetlistCommand = new AsyncRelayCommand(p => MoveTrackInSetlistAsync(p as TrackItemViewModel, 1));
        RemoveTrackFromSetlistCommand = new AsyncRelayCommand(p => RemoveTrackFromSetlistAsync(p as TrackItemViewModel));
        ManageBackingTrackCommand = new AsyncRelayCommand(p => ManageBackingTrackAsync(p as TrackItemViewModel));
        PlayTrackCommand = new RelayCommand(p =>
        {
            if (p is TrackItemViewModel item)
            {
                // Tocando de uma setlist, as backings começam como ela mandar.
                var setlist = NavigationMode == LibraryNavigationMode.Setlist ? SelectedSetlist : null;
                _playingSetlistId = setlist?.Id;
                _ = PlayerViewModel.PlayTrackAsync(item.Track, GetPlaybackContext(item), setlist?.BackingStartMode, setlist?.PresetMapName);
            }
        });

    }

    /// <summary>
    /// Carrega músicas e Setlists do banco local.
    /// </summary>
    public async Task LoadAsync()
    {
        IsBusy = true;
        try
        {
            await ReloadDataInternalAsync();
            StatusMessage = Loc.T("Status_Loaded", _allTracks.Count, Setlists.Count);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// Abre o seletor (com seleção múltipla). Uma música → fluxo simples com avisos específicos;
    /// várias → importação em lote com um único resumo no final.
    /// </summary>
    public async Task ImportTrackAsync()
    {
        var paths = _interactionService.PickAudioFilesToImport()
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        switch (paths.Count)
        {
            case 0:
                return;
            case 1:
                await ImportTrackFromPathAsync(paths[0]);
                break;
            default:
                var result = await ImportTracksFromPathsAsync(paths);
                if (result.HasProblems)
                    _interactionService.ShowInfo(Loc.T("Dlg_ImportDoneTitle"), result.DetailedReport);
                break;
        }
    }

    /// <summary>
    /// Importa vários arquivos em sequência. Cada arquivo é independente: um erro não interrompe os
    /// demais. A biblioteca é recarregada UMA vez no final (e não a cada música).
    /// </summary>
    public async Task<ImportBatchResult> ImportTracksFromPathsAsync(IReadOnlyList<string> filePaths)
    {
        ArgumentNullException.ThrowIfNull(filePaths);

        var result = new ImportBatchResult();
        IsBusy = true;
        try
        {
            for (var i = 0; i < filePaths.Count; i++)
            {
                var path = filePaths[i];
                StatusMessage = Loc.T("Status_Importing", i + 1, filePaths.Count, Path.GetFileName(path));

                try
                {
                    result.Imported.Add(await _trackImportService.ImportTrackAsync(path));
                }
                catch (DuplicateEntityException)
                {
                    result.Duplicates.Add(path);
                }
                catch (UnsupportedAudioFormatException ex)
                {
                    result.Failures.Add(new ImportFailure(path, ex.Message));
                }
                catch (AudioFileAccessException ex)
                {
                    result.Failures.Add(new ImportFailure(path, ex.Message));
                }
                catch (Exception ex)
                {
                    // Qualquer outro problema (arquivo corrompido etc.) também não derruba o lote.
                    result.Failures.Add(new ImportFailure(path, ex.Message));
                }
            }

            if (result.Imported.Count > 0)
                await ReloadDataInternalAsync();

            StatusMessage = result.StatusSummary;
            return result;
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task ImportTrackFromPathAsync(string filePath)
    {
        IsBusy = true;
        try
        {
            var imported = await _trackImportService.ImportTrackAsync(filePath);
            await ReloadDataInternalAsync();
            StatusMessage = Loc.T("Status_Imported", imported.Title, imported.Artist);
        }
        catch (DuplicateEntityException)
        {
            StatusMessage = Loc.T("Status_ImportDuplicate");
            _interactionService.ShowInfo(Loc.T("Dlg_DuplicateTitle"), Loc.T("Dlg_DuplicateText"));
        }
        catch (UnsupportedAudioFormatException ex)
        {
            StatusMessage = ex.Message;
            _interactionService.ShowError(Loc.T("Dlg_UnsupportedTitle"), ex.Message);
        }
        catch (AudioFileAccessException ex)
        {
            StatusMessage = ex.Message;
            _interactionService.ShowError(Loc.T("Dlg_ReadErrorTitle"), ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task VerifyIntegrityAsync()
    {
        IsBusy = true;
        try
        {
            var report = await _integrityService.VerifyLibraryAsync();
            await ReloadDataInternalAsync();
            StatusMessage =
                Loc.T("Status_Integrity", report.TotalTracksChecked, report.TotalOfflineCount, report.MarkedOfflineCount, report.RestoredOnlineCount);
            if (report.BackingTracksChecked > 0)
                StatusMessage += " " + Loc.T("Status_IntegrityBacking", report.BackingTracksChecked, report.BackingOfflineCount);
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task RelinkTrackAsync(TrackItemViewModel? trackItem)
    {
        if (trackItem is null)
            return;

        var newPath = _interactionService.PickAudioFileToRelink(trackItem.Title);
        if (string.IsNullOrWhiteSpace(newPath))
            return;

        await RelinkTrackToPathAsync(trackItem.Id, newPath);
    }

    public async Task RelinkTrackToPathAsync(Guid trackId, string newFilePath)
    {
        IsBusy = true;
        try
        {
            var relinked = await _integrityService.RelinkTrackAsync(trackId, newFilePath);
            _albumArtByTrack.Remove(trackId); // arquivo voltou: a capa deve ser lida de novo
            await ReloadDataInternalAsync();
            StatusMessage = Loc.T("Status_Relocated", relinked.Title);
        }
        catch (DuplicateEntityException ex)
        {
            StatusMessage = ex.Message;
            _interactionService.ShowError(Loc.T("Dlg_RelocateConflictTitle"), ex.Message);
        }
        catch (Exception ex) when (ex is UnsupportedAudioFormatException or AudioFileAccessException or EntityNotFoundException)
        {
            StatusMessage = ex.Message;
            _interactionService.ShowError(Loc.T("Dlg_RelocateErrorTitle"), ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task RemoveTrackFromLibraryAsync(TrackItemViewModel? trackItem)
    {
        if (trackItem is null)
            return;

        var confirmed = _interactionService.Confirm(
            Loc.T("Dlg_RemoveTitle"),
            Loc.T("Dlg_RemoveText", trackItem.Title));

        if (!confirmed)
            return;

        IsBusy = true;
        try
        {
            await _integrityService.RemoveTrackAsync(trackItem.Id);
            await ReloadDataInternalAsync();
            StatusMessage = Loc.T("Status_Removed", trackItem.Title);
        }
        finally
        {
            IsBusy = false;
        }
    }

    #region Backing tracks

    public async Task ManageBackingTrackAsync(TrackItemViewModel? trackItem)
    {
        if (trackItem is null || _backingService is null)
            return;

        var existing = await _backingService.GetForTrackAsync(trackItem.Id);
        if (existing is not null)
        {
            var action = _interactionService.AskBackingTrackAction(
                trackItem.Title, Path.GetFileName(existing.FilePath), existing.IsOffline);

            if (action == BackingTrackAction.Remove)
            {
                await UnlinkBackingTrackAsync(trackItem.Id, trackItem.Title);
                return;
            }

            if (action != BackingTrackAction.ChangeFile)
                return;
        }

        var path = _interactionService.PickBackingTrackFile(trackItem.Title);
        if (string.IsNullOrWhiteSpace(path))
            return;

        await LinkBackingTrackAsync(trackItem.Id, trackItem.Title, path);
    }

    /// <summary>Vincula (ou troca/relocaliza) a backing da música e atualiza selo e player.</summary>
    public async Task LinkBackingTrackAsync(Guid trackId, string trackTitle, string filePath)
    {
        if (_backingService is null)
            return;

        IsBusy = true;
        try
        {
            await _backingService.LinkAsync(trackId, filePath);
            await RefreshBackingBadgesAsync();
            await PlayerViewModel.ReloadBackingAsync(trackId);
            StatusMessage = Loc.T("Status_BackingLinked", trackTitle);
        }
        catch (Exception ex) when (ex is UnsupportedAudioFormatException or AudioFileAccessException or EntityNotFoundException or DuplicateEntityException)
        {
            StatusMessage = ex.Message;
            _interactionService.ShowError(Loc.T("Dlg_BackingErrorTitle"), ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Remove o vínculo (o arquivo no disco continua lá).</summary>
    public async Task UnlinkBackingTrackAsync(Guid trackId, string trackTitle)
    {
        if (_backingService is null)
            return;

        IsBusy = true;
        try
        {
            await _backingService.UnlinkAsync(trackId);
            await RefreshBackingBadgesAsync();
            await PlayerViewModel.ReloadBackingAsync(trackId);
            StatusMessage = Loc.T("Status_BackingRemoved", trackTitle);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task RefreshBackingBadgesAsync()
    {
        if (_backingService is not null)
        {
            try
            {
                _backingByTrack = await _backingService.GetAllByTrackAsync();
            }
            catch (Exception)
            {
                // Selo é só informativo: sem banco, fica como estava.
            }
        }

        ApplyBackingBadges();
    }

    private void ApplyBackingBadges()
    {
        var items = DisplayedTracks
            .Concat(Albums.SelectMany(a => a.Tracks))
            .Concat(ArtistGroups.SelectMany(g => g.Albums).SelectMany(a => a.Tracks));
        if (SelectedAlbum is not null)
            items = items.Concat(SelectedAlbum.Tracks);

        foreach (var item in items)
            item.ApplyBacking(_backingByTrack.GetValueOrDefault(item.Id));
    }

    #endregion

    public async Task CreateSetlistAsync()
    {
        var name = _interactionService.PromptForText(Loc.T("Dlg_NewSetlistTitle"), Loc.T("Dlg_NewSetlistPrompt"));
        if (string.IsNullOrWhiteSpace(name))
            return;

        await CreateSetlistByNameAsync(name);
    }

    public async Task CreateSetlistByNameAsync(string name)
    {
        try
        {
            var created = await _setlistRepository.AddAsync(new Setlist(Guid.NewGuid(), name, DateTimeOffset.UtcNow));
            await ReloadSetlistsAsync(selectSetlistId: created.Id);

            // Abre a Setlist recém-criada (antes ela ficava destacada na lateral, mas a tela
            // continuava em outra visão — e clicar nela não fazia nada, pois já "estava selecionada").
            NavigationMode = LibraryNavigationMode.Setlist;
            await LoadSelectedSetlistTracksAsync();
            StatusMessage = Loc.T("Status_SetlistCreated", created.Name);
        }
        catch (DuplicateEntityException ex)
        {
            StatusMessage = ex.Message;
            _interactionService.ShowError("Setlist duplicada", ex.Message);
        }
        catch (ArgumentException ex)
        {
            StatusMessage = ex.Message;
            _interactionService.ShowError("Nome inválido", ex.Message);
        }
    }

    public async Task RenameSelectedSetlistAsync(SetlistItemViewModel? setlist = null)
    {
        setlist ??= SelectedSetlist;
        if (setlist is null)
            return;

        var newName = _interactionService.PromptForText(Loc.T("Dlg_RenameSetlistTitle"), Loc.T("Dlg_RenameSetlistPrompt"), setlist.Name);
        if (string.IsNullOrWhiteSpace(newName))
            return;

        await RenameSetlistAsync(setlist.Id, newName);
    }

    public async Task RenameSetlistAsync(Guid setlistId, string newName)
    {
        var existing = await _setlistRepository.GetByIdAsync(setlistId);
        if (existing is null)
            return;

        try
        {
            var updated = existing.WithName(newName); // mantém a escolha de backing da setlist
            await _setlistRepository.UpdateAsync(updated);
            await ReloadSetlistsAsync(selectSetlistId: SelectedSetlist?.Id);
            StatusMessage = Loc.T("Status_SetlistRenamed", updated.Name);
        }
        catch (DuplicateEntityException ex)
        {
            StatusMessage = ex.Message;
            _interactionService.ShowError("Setlist duplicada", ex.Message);
        }
        catch (ArgumentException ex)
        {
            StatusMessage = ex.Message;
            _interactionService.ShowError("Nome inválido", ex.Message);
        }
    }

    public async Task DeleteSelectedSetlistAsync(SetlistItemViewModel? setlist = null)
    {
        setlist ??= SelectedSetlist;
        if (setlist is null)
            return;

        var confirmed = _interactionService.Confirm(
            Loc.T("Dlg_DeleteSetlistTitle"),
            Loc.T("Dlg_DeleteSetlistText", setlist.Name));

        if (!confirmed)
            return;

        await DeleteSetlistAsync(setlist.Id);
    }

    /// <summary>
    /// Escolha da setlist: as músicas com backing começam em Original ou Backing (as que têm
    /// escolha própria no player continuam como estão). Se a setlist estiver tocando, vale a
    /// partir da próxima música.
    /// </summary>
    public async Task SetSetlistBackingStartAsync(SetlistItemViewModel? setlist, AudioSourceMode mode)
    {
        if (setlist is null)
            return;

        var existing = await _setlistRepository.GetByIdAsync(setlist.Id);
        if (existing is null)
            return;

        await _setlistRepository.UpdateAsync(existing.WithBackingStartMode(mode));
        setlist.BackingStartMode = mode;

        if (_playingSetlistId == setlist.Id)
            PlayerViewModel.QueueBackingStartMode = mode;

        var modeName = Loc.T(mode == AudioSourceMode.Backing ? "Settings_BackingStartBacking" : "Settings_BackingStartOriginal");
        StatusMessage = Loc.T("Status_SetlistBackingStart", setlist.Name, modeName);
    }

    /// <summary>
    /// Opcional: a setlist pede um mapa de presets pelo nome (ex.: "Base"). Músicas sem um mapa com
    /// esse nome usam o próprio mapa escolhido. Se a setlist estiver tocando, vale na hora.
    /// </summary>
    public async Task SetSetlistPresetMapAsync(SetlistItemViewModel? setlist)
    {
        if (setlist is null)
            return;

        var names = _presetMapRepository is null ? [] : await _presetMapRepository.GetAllNamesAsync();
        var options = new List<string> { Loc.T("Setlist_PresetMapEachSong") };
        options.AddRange(names);
        if (setlist.PresetMapName is { } current && !names.Any(n => PresetMap.IsSameName(n, current)))
            options.Add(current); // nome que nenhuma música tem mais: continua visível

        var selectedIndex = setlist.PresetMapName is null
            ? 0
            : Math.Max(0, options.FindIndex(1, o => PresetMap.IsSameName(o, setlist.PresetMapName)));
        var index = _interactionService.PromptForChoice(
            Loc.T("Dlg_SetlistPresetMapTitle", setlist.Name),
            Loc.T("Dlg_SetlistPresetMapPrompt"),
            options,
            selectedIndex);
        if (index is not { } chosenIndex || chosenIndex < 0 || chosenIndex >= options.Count)
            return;

        var chosen = chosenIndex == 0 ? null : options[chosenIndex];
        var existing = await _setlistRepository.GetByIdAsync(setlist.Id);
        if (existing is null)
            return;

        await _setlistRepository.UpdateAsync(existing.WithPresetMapName(chosen));
        setlist.PresetMapName = chosen;

        if (_playingSetlistId == setlist.Id)
            PlayerViewModel.QueuePresetMapName = chosen;

        StatusMessage = chosen is null
            ? Loc.T("Status_SetlistPresetMapEachSong", setlist.Name)
            : Loc.T("Status_SetlistPresetMap", setlist.Name, chosen);
    }

    public async Task DeleteSetlistAsync(Guid setlistId)
    {
        await _setlistRepository.DeleteAsync(setlistId);
        if (SelectedSetlist?.Id == setlistId)
        {
            SelectedSetlist = null;
            NavigationMode = LibraryNavigationMode.AllTracks;
        }

        await ReloadDataInternalAsync();
        StatusMessage = Loc.T("Status_SetlistDeleted");
    }

    public async Task AddTrackToSetlistInteractiveAsync(TrackItemViewModel? trackItem)
    {
        if (trackItem is null)
            return;

        if (Setlists.Count == 0)
        {
            _interactionService.ShowInfo(Loc.T("Dlg_NoSetlistTitle"), Loc.T("Dlg_NoSetlistText"));
            return;
        }

        var chosenSetlist = _interactionService.PickSetlist(Setlists.ToList(), trackItem.Title);
        if (chosenSetlist is null)
            return;

        await AddTrackToSetlistAsync(chosenSetlist.Id, trackItem.Id);
    }

    public async Task AddTrackToSetlistAsync(Guid setlistId, Guid trackId)
    {
        try
        {
            await _setlistRepository.AddTrackAsync(setlistId, trackId);
            if (SelectedSetlist?.Id == setlistId)
            {
                await LoadSelectedSetlistTracksAsync();
            }

            StatusMessage = Loc.T("Status_AddedToSetlist");
        }
        catch (DuplicateEntityException)
        {
            StatusMessage = Loc.T("Status_AlreadyInSetlist");
            _interactionService.ShowInfo(Loc.T("Dlg_AlreadyAddedTitle"), Loc.T("Dlg_AlreadyAddedText"));
        }
    }

    public async Task MoveTrackInSetlistAsync(TrackItemViewModel? trackItem, int delta)
    {
        if (trackItem is null) return;
        var currentIndex = IndexOfDisplayed(trackItem.Id);
        if (currentIndex < 0) return;
        await MoveTrackInSetlistToIndexAsync(trackItem, currentIndex + delta);
    }

    /// <summary>
    /// Move uma faixa da Setlist aberta para a posição <paramref name="targetIndex"/> (0 = topo).
    /// Usado pelos botões ↑/↓ e pelo arrastar-e-soltar. Persiste a nova ordem no banco.
    /// </summary>
    public async Task MoveTrackInSetlistToIndexAsync(TrackItemViewModel? trackItem, int targetIndex)
    {
        if (trackItem is null || SelectedSetlist is null || NavigationMode != LibraryNavigationMode.Setlist)
            return;

        var currentIndex = IndexOfDisplayed(trackItem.Id);
        if (currentIndex < 0 || targetIndex < 0 || targetIndex >= DisplayedTracks.Count || targetIndex == currentIndex)
            return;

        var orderedIds = DisplayedTracks.Select(t => t.Id).ToList();
        orderedIds.RemoveAt(currentIndex);
        orderedIds.Insert(targetIndex, trackItem.Id);

        await _setlistRepository.ReorderTracksAsync(SelectedSetlist.Id, orderedIds);
        await LoadSelectedSetlistTracksAsync();
        StatusMessage = Loc.T("Status_SetlistReordered", SelectedSetlist.Name);
    }

    private int IndexOfDisplayed(Guid trackId)
    {
        for (var i = 0; i < DisplayedTracks.Count; i++)
            if (DisplayedTracks[i].Id == trackId) return i;
        return -1;
    }

    public async Task RemoveTrackFromSetlistAsync(TrackItemViewModel? trackItem)
    {
        if (trackItem is null || SelectedSetlist is null)
            return;

        await _setlistRepository.RemoveTrackAsync(SelectedSetlist.Id, trackItem.Id);
        await LoadSelectedSetlistTracksAsync();
        StatusMessage = Loc.T("Status_RemovedFromSetlist", trackItem.Title, SelectedSetlist.Name);
    }

    /// <summary>Abre a página de um álbum na visão Álbuns.</summary>
    public void OpenAlbum(AlbumGroupViewModel album)
    {
        ArgumentNullException.ThrowIfNull(album);
        SelectedSetlist = null;
        NavigationMode = LibraryNavigationMode.Albums;
        SelectedAlbum = album;
    }

    /// <summary>
    /// Fila de reprodução coerente com o que está na tela: o álbum aberto, o álbum da faixa
    /// (visão Artistas) ou a lista exibida (Todas as Músicas / Setlist).
    /// </summary>
    public IEnumerable<Track> GetPlaybackContext(TrackItemViewModel item)
    {
        ArgumentNullException.ThrowIfNull(item);

        if (NavigationMode == LibraryNavigationMode.Albums && SelectedAlbum is not null)
            return SelectedAlbum.Tracks.Select(t => t.Track).ToList();

        if (NavigationMode == LibraryNavigationMode.Artists)
        {
            var album = ArtistGroups.SelectMany(a => a.Albums).FirstOrDefault(a => a.Tracks.Contains(item));
            if (album is not null)
                return album.Tracks.Select(t => t.Track).ToList();
        }

        return DisplayedTracks.Select(t => t.Track).ToList();
    }

    #region Capas de álbum

    /// <summary>
    /// Busca as capas de todas as faixas (em segundo plano, uma por vez) e aplica
    /// a cada item visível assim que chegam. Capas já conhecidas não são buscadas de novo.
    /// </summary>
    public async Task LoadAlbumArtAsync()
    {
        if (_albumArtService is null) return;

        foreach (var track in _allTracks.ToList())
        {
            if (_albumArtByTrack.ContainsKey(track.Id)) continue;

            string? path;
            try
            {
                path = await _albumArtService.GetAlbumArtPathAsync(track);
            }
            catch (Exception)
            {
                path = null;
            }

            _albumArtByTrack[track.Id] = path;
            if (path is not null)
                ApplyAlbumArt(track.Id, path);
        }
    }

    private void ApplyAlbumArt(Guid trackId, string? path)
    {
        foreach (var item in DisplayedTracks.Where(t => t.Id == trackId))
            item.AlbumArtPath = path;

        foreach (var album in ArtistGroups.SelectMany(a => a.Albums).Concat(Albums))
        {
            if (album.Tracks.Any(t => t.Id == trackId))
                album.ApplyAlbumArt(trackId, path);
        }
    }

    /// <summary>Preenche itens recém-criados com as capas já conhecidas (sem nova leitura).</summary>
    private void ApplyKnownAlbumArt()
    {
        foreach (var (trackId, path) in _albumArtByTrack)
        {
            if (path is not null)
                ApplyAlbumArt(trackId, path);
        }
    }

    private TrackItemViewModel CreateTrackItem(Track track)
    {
        var item = new TrackItemViewModel(track)
        {
            AlbumArtPath = _albumArtByTrack.GetValueOrDefault(track.Id)
        };
        item.ApplyBacking(_backingByTrack.GetValueOrDefault(track.Id));
        return item;
    }

    #endregion

    private async Task ReloadDataInternalAsync()
    {
        var tracks = await _trackRepository.GetAllAsync();
        _allTracks.Clear();
        _allTracks.AddRange(tracks);

        // Faixas que saíram da biblioteca deixam de ter capa memorizada.
        foreach (var id in _albumArtByTrack.Keys.Where(id => _allTracks.All(t => t.Id != id)).ToList())
            _albumArtByTrack.Remove(id);

        RebuildTuningFilterOptions();
        RebuildArtistGroups();
        RebuildAlbums();
        await ReloadSetlistsAsync(selectSetlistId: SelectedSetlist?.Id);

        if (NavigationMode == LibraryNavigationMode.AllTracks)
        {
            RefreshDisplayedAllTracks();
        }
        else if (NavigationMode == LibraryNavigationMode.Setlist)
        {
            await LoadSelectedSetlistTracksAsync();
        }

        await RefreshBackingBadgesAsync();
        _ = LoadAlbumArtAsync();
    }

    private void RebuildAlbums()
    {
        var openAlbum = SelectedAlbum;
        Albums.Clear();
        foreach (var group in LibraryOrganizer.GroupByAlbum(FilteredTracks()))
            Albums.Add(new AlbumGroupViewModel(group) { TuningSummary = AlbumTuningSummary(group) });

        // Mantém aberto o mesmo álbum após recarregar (ex.: após remover uma faixa dele).
        if (openAlbum is not null)
        {
            SelectedAlbum = Albums.FirstOrDefault(a =>
                string.Equals(a.Album, openAlbum.Album, StringComparison.CurrentCultureIgnoreCase) &&
                string.Equals(a.Artist, openAlbum.Artist, StringComparison.CurrentCultureIgnoreCase));
        }

        ApplyKnownAlbumArt();
    }

    private void RebuildArtistGroups()
    {
        var grouped = LibraryOrganizer.GroupByArtistAndAlbum(FilteredTracks());
        ArtistGroups.Clear();
        foreach (var group in grouped)
        {
            var artist = new ArtistGroupViewModel(group);
            foreach (var (album, albumGroup) in artist.Albums.Zip(group.Albums))
                album.TuningSummary = AlbumTuningSummary(albumGroup);
            ArtistGroups.Add(artist);
        }
        ApplyKnownAlbumArt();
    }

    private void RefreshDisplayedAllTracks()
    {
        DisplayedTracks.Clear();
        foreach (var track in FilteredTracks())
        {
            DisplayedTracks.Add(CreateTrackItem(track));
        }
    }

    #region Afinação

    /// <summary>Músicas que passam no filtro de afinação.</summary>
    private IEnumerable<Track> FilteredTracks()
    {
        var filter = SelectedTuningFilter;
        return filter?.Kind switch
        {
            TuningFilterKind.None => _allTracks.Where(t => t.Tuning is null),
            TuningFilterKind.Tuning => _allTracks.Where(t => GuitarTuning.AreSame(t.Tuning, filter.Tuning)),
            _ => _allTracks
        };
    }

    /// <summary>Todas as músicas do álbum na biblioteca (não só as visíveis pelo filtro).</summary>
    private List<Track> AllTracksOfAlbum(string album, string artist) => _allTracks
        .Where(t => string.Equals(t.Album, album, StringComparison.CurrentCultureIgnoreCase)
                 && string.Equals(t.Artist, artist, StringComparison.CurrentCultureIgnoreCase))
        .ToList();

    private TuningSummary AlbumTuningSummary(AlbumGroup group) =>
        GuitarTuning.Summarize(AllTracksOfAlbum(group.Album, group.Artist).Select(t => t.Tuning));

    /// <summary>Monta o filtro: Todas, Sem afinação e as afinações usadas (comuns primeiro).</summary>
    private void RebuildTuningFilterOptions()
    {
        var previous = SelectedTuningFilter;
        TuningFilterOptions.Clear();
        TuningFilterOptions.Add(new TuningFilterOption(TuningFilterKind.All, null, Loc.T("Tuning_FilterAll")));
        TuningFilterOptions.Add(new TuningFilterOption(TuningFilterKind.None, null, Loc.T("Tuning_FilterNone")));
        foreach (var tuning in GuitarTuning.SortForDisplay(_allTracks.Select(t => t.Tuning).OfType<string>()))
            TuningFilterOptions.Add(new TuningFilterOption(TuningFilterKind.Tuning, tuning, tuning));

        // Mantém o filtro escolhido se ele ainda existir; senão, volta para "Todas".
        var keep = previous is null ? null : TuningFilterOptions.FirstOrDefault(o => o.Matches(previous));
        _selectedTuningFilter = keep ?? TuningFilterOptions[0];
        OnPropertyChanged(nameof(SelectedTuningFilter));
        OnPropertyChanged(nameof(IsTuningFilterActive));
    }

    private void ApplyTuningFilter()
    {
        RebuildArtistGroups();
        RebuildAlbums();
        if (NavigationMode == LibraryNavigationMode.AllTracks)
            RefreshDisplayedAllTracks();
        ApplyBackingBadges();
    }

    /// <summary>Sugestões do diálogo: as afinações personalizadas já usadas na biblioteca (as prontas vêm de <see cref="GuitarTuning.Groups"/>).</summary>
    private IReadOnlyList<string> TuningSuggestions() =>
        GuitarTuning.SortForDisplay(_allTracks.Select(t => t.Tuning).OfType<string>().Where(t => !GuitarTuning.IsPreset(t)));

    public async Task SetTrackTuningInteractiveAsync(TrackItemViewModel? trackItem)
    {
        if (trackItem is null)
            return;

        var choice = _interactionService.PromptForTuning(
            Loc.T("Dlg_TuningTitle", trackItem.Title), Loc.T("Dlg_TuningPrompt"), trackItem.Tuning, TuningSuggestions());
        if (choice is null)
            return;

        await SetTuningAsync([trackItem.Id], choice.Tuning, trackItem.Title);
    }

    public async Task SetAlbumTuningInteractiveAsync(AlbumGroupViewModel? album)
    {
        if (album is null)
            return;

        var tracks = AllTracksOfAlbum(album.Album, album.Artist);
        if (tracks.Count == 0)
            return;

        var summary = GuitarTuning.Summarize(tracks.Select(t => t.Tuning));
        var choice = _interactionService.PromptForTuning(
            Loc.T("Dlg_TuningTitle", album.Album),
            Loc.T("Dlg_AlbumTuningPrompt", tracks.Count),
            summary.Kind == TuningSummaryKind.Single ? summary.Tuning : null,
            TuningSuggestions());
        if (choice is null)
            return;

        await SetTuningAsync(tracks.Select(t => t.Id).ToList(), choice.Tuning, album.Album);
    }

    /// <summary>
    /// Botão direito → "BPM...": abre o editor (detectar, ½, ×2, contagem da música) e grava ao confirmar.
    /// </summary>
    public async Task SetTrackBpmInteractiveAsync(TrackItemViewModel? trackItem)
    {
        if (trackItem is null)
            return;

        var editor = new BpmEditorViewModel(trackItem.Track, _bpmDetector);
        if (!_interactionService.EditBpm(Loc.T("Dlg_BpmTitle", trackItem.Title), editor))
            return;

        await SetBpmAsync(trackItem.Id, editor.ResultBpm, editor.CountInMode, trackItem.Title);
    }

    /// <summary>Grava o BPM (null = sem BPM) e a contagem da música, recarrega e avisa o player.</summary>
    public async Task SetBpmAsync(Guid trackId, double? bpm, CountInMode countInMode, string subject)
    {
        var normalized = CountIn.NormalizeBpm(bpm);
        await _trackRepository.SetBpmAsync(trackId, normalized, countInMode);
        await ReloadDataInternalAsync();

        foreach (var track in _allTracks.Where(t => t.Id == trackId))
            PlayerViewModel.ApplyTrackUpdate(track);

        StatusMessage = normalized is null
            ? Loc.T("Status_BpmCleared", subject)
            : Loc.T("Status_BpmSet", subject, PlayerViewModel.FormatBpm(normalized.Value));
    }

    /// <summary>Grava a afinação (null = sem afinação), recarrega a biblioteca e avisa o player.</summary>
    public async Task SetTuningAsync(IReadOnlyCollection<Guid> trackIds, string? tuning, string subject)
    {
        string? normalized;
        try
        {
            normalized = GuitarTuning.Normalize(tuning);
        }
        catch (ArgumentException ex)
        {
            StatusMessage = ex.Message;
            _interactionService.ShowError(Loc.T("Tuning_Label"), Loc.T("Err_TuningTooLong", GuitarTuning.MaxLength));
            return;
        }

        await _trackRepository.SetTuningAsync(trackIds, normalized);
        await ReloadDataInternalAsync();

        foreach (var track in _allTracks.Where(t => trackIds.Contains(t.Id)))
            PlayerViewModel.ApplyTrackUpdate(track);

        StatusMessage = normalized is null
            ? Loc.T("Status_TuningCleared", subject)
            : Loc.T("Status_TuningSet", subject, normalized);
    }

    #endregion

    private async Task ReloadSetlistsAsync(Guid? selectSetlistId = null)
    {
        var list = await _setlistRepository.GetAllAsync();
        Setlists.Clear();
        foreach (var s in list)
        {
            Setlists.Add(new SetlistItemViewModel(s, DefaultBackingMode));
        }

        if (selectSetlistId.HasValue)
        {
            var match = Setlists.FirstOrDefault(s => s.Id == selectSetlistId.Value);
            if (match is not null)
            {
                _selectedSetlist = match;
                OnPropertyChanged(nameof(SelectedSetlist));
                OnPropertyChanged(nameof(CurrentViewTitle));
                RenameSetlistCommand.RaiseCanExecuteChanged();
                DeleteSetlistCommand.RaiseCanExecuteChanged();
            }
        }
    }

    private async Task LoadSelectedSetlistTracksAsync()
    {
        DisplayedTracks.Clear();
        if (SelectedSetlist is null)
            return;

        var setlistTracks = await _setlistRepository.GetTracksAsync(SelectedSetlist.Id);
        var tracksById = _allTracks.ToDictionary(t => t.Id);

        foreach (var st in setlistTracks)
        {
            if (tracksById.TryGetValue(st.TrackId, out var track))
            {
                DisplayedTracks.Add(CreateTrackItem(track));
            }
        }
    }
}
