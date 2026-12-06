using System.Collections.ObjectModel;
using TANKGManager.Core.Exceptions;
using TANKGManager.Core.Models;
using TANKGManager.Core.Repositories;
using TANKGManager.Core.Services;

namespace TANKGManager.Core.ViewModels;

/// <summary>
/// ViewModel principal para gerenciamento da biblioteca musical e Setlists.
/// </summary>
public sealed class LibraryViewModel : ViewModelBase
{
    private readonly ITrackRepository _trackRepository;
    private readonly ISetlistRepository _setlistRepository;
    private readonly ITrackImportService _trackImportService;
    private readonly ILibraryIntegrityService _integrityService;
    private readonly IUserInteractionService _interactionService;

    private readonly List<Track> _allTracks = [];
    private LibraryNavigationMode _navigationMode = LibraryNavigationMode.AllTracks;
    private SetlistItemViewModel? _selectedSetlist;
    private TrackItemViewModel? _selectedTrack;
    private string _statusMessage = "Biblioteca pronta.";
    private bool _isBusy;

    public ObservableCollection<TrackItemViewModel> DisplayedTracks { get; } = [];
    public ObservableCollection<ArtistGroupViewModel> ArtistGroups { get; } = [];
    public ObservableCollection<SetlistItemViewModel> Setlists { get; } = [];

    public PlayerViewModel PlayerViewModel { get; }

    public LibraryNavigationMode NavigationMode
    {
        get => _navigationMode;
        private set
        {
            if (SetProperty(ref _navigationMode, value))
            {
                OnPropertyChanged(nameof(IsAllTracksSelected));
                OnPropertyChanged(nameof(IsArtistsAlbumsSelected));
                OnPropertyChanged(nameof(IsSetlistSelected));
                OnPropertyChanged(nameof(CurrentViewTitle));
                OnPropertyChanged(nameof(IsFlatTrackListVisible));
            }
        }
    }

    public bool IsAllTracksSelected => NavigationMode == LibraryNavigationMode.AllTracks;
    public bool IsArtistsAlbumsSelected => NavigationMode == LibraryNavigationMode.ArtistsAndAlbums;
    public bool IsSetlistSelected => NavigationMode == LibraryNavigationMode.Setlist;
    public bool IsFlatTrackListVisible => NavigationMode != LibraryNavigationMode.ArtistsAndAlbums;

    public string CurrentViewTitle => NavigationMode switch
    {
        LibraryNavigationMode.AllTracks => "Todas as Músicas",
        LibraryNavigationMode.ArtistsAndAlbums => "Artistas e Álbuns",
        LibraryNavigationMode.Setlist => SelectedSetlist is not null ? $"Setlist: {SelectedSetlist.Name}" : "Setlist",
        _ => "Biblioteca"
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
    public RelayCommand SelectArtistsAlbumsCommand { get; }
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

    public LibraryViewModel(
        ITrackRepository trackRepository,
        ISetlistRepository setlistRepository,
        ITrackImportService trackImportService,
        ILibraryIntegrityService integrityService,
        IUserInteractionService interactionService,
        PlayerViewModel playerViewModel)
    {
        _trackRepository = trackRepository ?? throw new ArgumentNullException(nameof(trackRepository));
        _setlistRepository = setlistRepository ?? throw new ArgumentNullException(nameof(setlistRepository));
        _trackImportService = trackImportService ?? throw new ArgumentNullException(nameof(trackImportService));
        _integrityService = integrityService ?? throw new ArgumentNullException(nameof(integrityService));
        _interactionService = interactionService ?? throw new ArgumentNullException(nameof(interactionService));
        PlayerViewModel = playerViewModel ?? throw new ArgumentNullException(nameof(playerViewModel));

        SelectAllTracksCommand = new RelayCommand(() =>
        {
            SelectedSetlist = null;
            NavigationMode = LibraryNavigationMode.AllTracks;
            RefreshDisplayedAllTracks();
        });

        SelectArtistsAlbumsCommand = new RelayCommand(() =>
        {
            SelectedSetlist = null;
            NavigationMode = LibraryNavigationMode.ArtistsAndAlbums;
        });

        ImportTrackCommand = new AsyncRelayCommand(ImportTrackAsync);
        VerifyIntegrityCommand = new AsyncRelayCommand(VerifyIntegrityAsync);
        RelinkTrackCommand = new AsyncRelayCommand(p => RelinkTrackAsync(p as TrackItemViewModel));
        RemoveTrackFromLibraryCommand = new AsyncRelayCommand(p => RemoveTrackFromLibraryAsync(p as TrackItemViewModel));
        AddTrackToSetlistCommand = new AsyncRelayCommand(p => AddTrackToSetlistInteractiveAsync(p as TrackItemViewModel));
        CreateSetlistCommand = new AsyncRelayCommand(CreateSetlistAsync);
        RenameSetlistCommand = new AsyncRelayCommand(RenameSelectedSetlistAsync, () => SelectedSetlist is not null);
        DeleteSetlistCommand = new AsyncRelayCommand(DeleteSelectedSetlistAsync, () => SelectedSetlist is not null);
        MoveTrackUpInSetlistCommand = new AsyncRelayCommand(p => MoveTrackInSetlistAsync(p as TrackItemViewModel, -1));
        MoveTrackDownInSetlistCommand = new AsyncRelayCommand(p => MoveTrackInSetlistAsync(p as TrackItemViewModel, 1));
        RemoveTrackFromSetlistCommand = new AsyncRelayCommand(p => RemoveTrackFromSetlistAsync(p as TrackItemViewModel));
        PlayTrackCommand = new RelayCommand(p =>
        {
            if (p is TrackItemViewModel item)
            {
                _ = PlayerViewModel.PlayTrackAsync(item.Track, DisplayedTracks.Select(t => t.Track));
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
            StatusMessage = $"{_allTracks.Count} música(s) e {Setlists.Count} setlist(s) carregadas.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task ImportTrackAsync()
    {
        var path = _interactionService.PickAudioFileToImport();
        if (string.IsNullOrWhiteSpace(path))
            return;

        await ImportTrackFromPathAsync(path);
    }

    public async Task ImportTrackFromPathAsync(string filePath)
    {
        IsBusy = true;
        try
        {
            var imported = await _trackImportService.ImportTrackAsync(filePath);
            await ReloadDataInternalAsync();
            StatusMessage = $"Música importada: {imported.Title} ({imported.Artist}).";
        }
        catch (DuplicateEntityException)
        {
            StatusMessage = "Importação ignorada: esta música já existe na biblioteca.";
            _interactionService.ShowInfo("Música duplicada", "Este arquivo (ou outro idêntico) já está cadastrado na biblioteca.");
        }
        catch (UnsupportedAudioFormatException ex)
        {
            StatusMessage = ex.Message;
            _interactionService.ShowError("Formato não suportado", ex.Message);
        }
        catch (AudioFileAccessException ex)
        {
            StatusMessage = ex.Message;
            _interactionService.ShowError("Erro ao ler arquivo", ex.Message);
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
                $"Integridade verificada: {report.TotalTracksChecked} faixa(s), " +
                $"{report.TotalOfflineCount} offline ({report.MarkedOfflineCount} nova(s), {report.RestoredOnlineCount} restaurada(s)).";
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
            await ReloadDataInternalAsync();
            StatusMessage = $"Arquivo relocalizado: {relinked.Title}.";
        }
        catch (DuplicateEntityException ex)
        {
            StatusMessage = ex.Message;
            _interactionService.ShowError("Conflito na relocalização", ex.Message);
        }
        catch (Exception ex) when (ex is UnsupportedAudioFormatException or AudioFileAccessException or EntityNotFoundException)
        {
            StatusMessage = ex.Message;
            _interactionService.ShowError("Erro ao relocalizar", ex.Message);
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
            "Remover da biblioteca",
            $"Deseja remover '{trackItem.Title}' da biblioteca?\n\nO arquivo original no disco NÃO será excluído.");

        if (!confirmed)
            return;

        IsBusy = true;
        try
        {
            await _integrityService.RemoveTrackAsync(trackItem.Id);
            await ReloadDataInternalAsync();
            StatusMessage = $"'{trackItem.Title}' removida da biblioteca (arquivo preservado no disco).";
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task CreateSetlistAsync()
    {
        var name = _interactionService.PromptForText("Nova Setlist", "Digite o nome da nova Setlist:");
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
            StatusMessage = $"Setlist '{created.Name}' criada.";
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

    public async Task RenameSelectedSetlistAsync()
    {
        if (SelectedSetlist is null)
            return;

        var newName = _interactionService.PromptForText("Renomear Setlist", "Novo nome da Setlist:", SelectedSetlist.Name);
        if (string.IsNullOrWhiteSpace(newName))
            return;

        await RenameSetlistAsync(SelectedSetlist.Id, newName);
    }

    public async Task RenameSetlistAsync(Guid setlistId, string newName)
    {
        var existing = await _setlistRepository.GetByIdAsync(setlistId);
        if (existing is null)
            return;

        try
        {
            var updated = new Setlist(existing.Id, newName, existing.CreatedAt);
            await _setlistRepository.UpdateAsync(updated);
            await ReloadSetlistsAsync(selectSetlistId: existing.Id);
            StatusMessage = $"Setlist renomeada para '{updated.Name}'.";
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

    public async Task DeleteSelectedSetlistAsync()
    {
        if (SelectedSetlist is null)
            return;

        var confirmed = _interactionService.Confirm(
            "Excluir Setlist",
            $"Deseja excluir a setlist '{SelectedSetlist.Name}'?\n\nAs músicas continuarão na sua biblioteca.");

        if (!confirmed)
            return;

        await DeleteSetlistAsync(SelectedSetlist.Id);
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
        StatusMessage = "Setlist excluída.";
    }

    public async Task AddTrackToSetlistInteractiveAsync(TrackItemViewModel? trackItem)
    {
        if (trackItem is null)
            return;

        if (Setlists.Count == 0)
        {
            _interactionService.ShowInfo("Nenhuma Setlist", "Crie uma Setlist primeiro no painel lateral para adicionar músicas.");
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

            StatusMessage = "Música adicionada à Setlist.";
        }
        catch (DuplicateEntityException)
        {
            StatusMessage = "Esta música já está nesta Setlist.";
            _interactionService.ShowInfo("Já adicionada", "Esta música já faz parte da Setlist selecionada.");
        }
    }

    public async Task MoveTrackInSetlistAsync(TrackItemViewModel? trackItem, int delta)
    {
        if (trackItem is null || SelectedSetlist is null)
            return;

        var currentIndex = -1;
        for (var i = 0; i < DisplayedTracks.Count; i++)
        {
            if (DisplayedTracks[i].Id == trackItem.Id)
            {
                currentIndex = i;
                break;
            }
        }

        var targetIndex = currentIndex + delta;
        if (currentIndex < 0 || targetIndex < 0 || targetIndex >= DisplayedTracks.Count)
            return;

        var orderedIds = DisplayedTracks.Select(t => t.Id).ToList();
        var movedId = orderedIds[currentIndex];
        orderedIds.RemoveAt(currentIndex);
        orderedIds.Insert(targetIndex, movedId);

        await _setlistRepository.ReorderTracksAsync(SelectedSetlist.Id, orderedIds);
        await LoadSelectedSetlistTracksAsync();
        StatusMessage = $"Ordem atualizada na Setlist '{SelectedSetlist.Name}'.";
    }

    public async Task RemoveTrackFromSetlistAsync(TrackItemViewModel? trackItem)
    {
        if (trackItem is null || SelectedSetlist is null)
            return;

        await _setlistRepository.RemoveTrackAsync(SelectedSetlist.Id, trackItem.Id);
        await LoadSelectedSetlistTracksAsync();
        StatusMessage = $"'{trackItem.Title}' removida da Setlist '{SelectedSetlist.Name}'.";
    }

    private async Task ReloadDataInternalAsync()
    {
        var tracks = await _trackRepository.GetAllAsync();
        _allTracks.Clear();
        _allTracks.AddRange(tracks);

        RebuildArtistGroups();
        await ReloadSetlistsAsync(selectSetlistId: SelectedSetlist?.Id);

        if (NavigationMode == LibraryNavigationMode.AllTracks)
        {
            RefreshDisplayedAllTracks();
        }
        else if (NavigationMode == LibraryNavigationMode.Setlist)
        {
            await LoadSelectedSetlistTracksAsync();
        }
    }

    private void RebuildArtistGroups()
    {
        var grouped = LibraryOrganizer.GroupByArtistAndAlbum(_allTracks);
        ArtistGroups.Clear();
        foreach (var group in grouped)
        {
            ArtistGroups.Add(new ArtistGroupViewModel(group));
        }
    }

    private void RefreshDisplayedAllTracks()
    {
        DisplayedTracks.Clear();
        foreach (var track in _allTracks)
        {
            DisplayedTracks.Add(new TrackItemViewModel(track));
        }
    }

    private async Task ReloadSetlistsAsync(Guid? selectSetlistId = null)
    {
        var list = await _setlistRepository.GetAllAsync();
        Setlists.Clear();
        foreach (var s in list)
        {
            Setlists.Add(new SetlistItemViewModel(s));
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
                DisplayedTracks.Add(new TrackItemViewModel(track));
            }
        }
    }
}
