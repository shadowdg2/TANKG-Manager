using TANKGManager.Core.Localization;
using TANKGManager.Core.Models;
using TANKGManager.Core.Services;
using TANKGManager.Core.ViewModels;
using TANKGManager.Infrastructure.Import;
using TANKGManager.Infrastructure.Library;
using TANKGManager.Infrastructure.Persistence;
using TANKGManager.Tests.Import;
using TANKGManager.Tests.Persistence;

namespace TANKGManager.Tests.Library;

public sealed class LibraryViewModelTests : IDisposable
{
    private readonly string _tempDir;

    public LibraryViewModelTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"tankg_vm_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    private sealed class FakeUserInteractionService : IUserInteractionService
    {
        public string? NextImportPath { get; set; }
        public IReadOnlyList<string>? NextImportPaths { get; set; }
        public List<(string Title, string Message)> InfoMessages { get; } = [];
        public string? NextRelinkPath { get; set; }
        public string? NextPromptText { get; set; }
        public bool ConfirmResult { get; set; } = true;
        public Func<IReadOnlyList<SetlistItemViewModel>, SetlistItemViewModel?>? SetlistPicker { get; set; }
        public (int Bank, int Position)? NextBankPosition { get; set; }
        public string? NextBackingPath { get; set; }
        public BackingTrackAction NextBackingAction { get; set; } = BackingTrackAction.Cancel;
        public List<(string Title, string Message)> Errors { get; } = [];
        public List<(string FileName, bool IsOffline)> BackingQuestions { get; } = [];
        public TuningChoice? NextTuning { get; set; }
        public List<(string? Current, IReadOnlyList<string> Suggestions)> TuningQuestions { get; } = [];

        public IReadOnlyList<string> PickAudioFilesToImport() =>
            NextImportPaths ?? (NextImportPath is null ? [] : [NextImportPath]);
        public string? PickAudioFileToRelink(string trackTitle) => NextRelinkPath;
        public string? PickBackingTrackFile(string trackTitle) => NextBackingPath;
        public BackingTrackAction AskBackingTrackAction(string trackTitle, string currentFileName, bool isOffline)
        {
            BackingQuestions.Add((currentFileName, isOffline));
            return NextBackingAction;
        }
        public string? PromptForText(string title, string message, string initialValue = "") => NextPromptText;
        public int? NextChoice { get; set; }
        public List<IReadOnlyList<string>> ChoiceQuestions { get; } = [];
        public int? PromptForChoice(string title, string message, IReadOnlyList<string> options, int selectedIndex)
        {
            ChoiceQuestions.Add(options);
            return NextChoice;
        }

        /// <summary>Diálogo "BPM...": o teste mexe no editor e devolve se confirmou (padrão: cancelou).</summary>
        public Func<BpmEditorViewModel, bool>? BpmEditor { get; set; }
        public bool EditBpm(string title, BpmEditorViewModel editor) => BpmEditor?.Invoke(editor) ?? false;

        public TuningChoice? PromptForTuning(string title, string message, string? currentTuning, IReadOnlyList<string> suggestions)
        {
            TuningQuestions.Add((currentTuning, suggestions));
            return NextTuning;
        }
        public SetlistItemViewModel? PickSetlist(IReadOnlyList<SetlistItemViewModel> setlists, string trackTitle) =>
            SetlistPicker?.Invoke(setlists) ?? setlists.FirstOrDefault();
        public bool Confirm(string title, string message) => ConfirmResult;
        public void ShowInfo(string title, string message) => InfoMessages.Add((title, message));
        public void ShowError(string title, string message) => Errors.Add((title, message));
        public (int Bank, int Position)? PromptForBankAndPosition(string title, string message, int initialBank = 1, int initialPosition = 1) => NextBankPosition;
    }

    [Fact]
    public async Task LibraryViewModel_SupportsImportSetlistsReorderingAndOfflineUpdates()
    {
        var db = new TempSqliteDatabase();
        await db.InitializeAsync();
        try
        {
            var wav1 = Path.Combine(_tempDir, "Alpha.wav");
            var wav2 = Path.Combine(_tempDir, "Beta.wav");
            TestWavGenerator.CreateSilentWav(wav1, 300);
            TestWavGenerator.CreateSilentWav(wav2, 500);

            var trackRepo = new SqliteTrackRepository(db.ConnectionFactory);
            var setlistRepo = new SqliteSetlistRepository(db.ConnectionFactory);
            var hasher = new Sha256FileHasher();
            var importService = new TrackImportService(trackRepo, new TagLibAudioMetadataReader(), hasher);
            var integrityService = new LibraryIntegrityService(trackRepo, hasher);
            var interaction = new FakeUserInteractionService();
            var mockEngine = new Moq.Mock<IAudioEngine>();

            var vm = new LibraryViewModel(trackRepo, setlistRepo, importService, integrityService, interaction, new PlayerViewModel(mockEngine.Object));
            await vm.LoadAsync();
            Assert.Empty(vm.DisplayedTracks);

            // Importar duas faixas
            interaction.NextImportPath = wav1;
            await vm.ImportTrackAsync();
            interaction.NextImportPath = wav2;
            await vm.ImportTrackAsync();

            Assert.Equal(2, vm.DisplayedTracks.Count);
            Assert.Single(vm.ArtistGroups);

            // Criar setlist e adicionar ambas as faixas
            interaction.NextPromptText = "Show ao Vivo";
            await vm.CreateSetlistAsync();
            Assert.Single(vm.Setlists);
            Assert.Equal("Show ao Vivo", vm.Setlists[0].Name);
            Assert.True(vm.IsSetlistSelected);          // a Setlist nova já abre
            Assert.Same(vm.Setlists[0], vm.SelectedSetlist);
            Assert.Empty(vm.DisplayedTracks);

            vm.SelectedSetlist = vm.Setlists[0];
            var alphaTrack = (await trackRepo.GetByFilePathAsync(wav1))!;
            var betaTrack = (await trackRepo.GetByFilePathAsync(wav2))!;

            await vm.AddTrackToSetlistAsync(vm.SelectedSetlist.Id, alphaTrack.Id);
            await vm.AddTrackToSetlistAsync(vm.SelectedSetlist.Id, betaTrack.Id);
            Assert.Equal(["Alpha", "Beta"], vm.DisplayedTracks.Select(t => t.Title).ToArray());

            // Mover Beta para cima
            await vm.MoveTrackInSetlistAsync(vm.DisplayedTracks[1], -1);
            Assert.Equal(["Beta", "Alpha"], vm.DisplayedTracks.Select(t => t.Title).ToArray());

            // Remover Alpha da Setlist
            await vm.RemoveTrackFromSetlistAsync(vm.DisplayedTracks[1]);
            Assert.Single(vm.DisplayedTracks);
            Assert.Equal("Beta", vm.DisplayedTracks[0].Title);

            // Excluir wav1 do disco e rodar verificação de integridade
            File.Delete(wav1);
            vm.SelectAllTracksCommand.Execute(null);
            await vm.VerifyIntegrityAsync();

            var alphaVm = vm.DisplayedTracks.Single(t => t.Id == alphaTrack.Id);
            var betaVm = vm.DisplayedTracks.Single(t => t.Id == betaTrack.Id);
            Assert.True(alphaVm.IsOffline);
            Assert.False(betaVm.IsOffline);

            // Remover Beta da biblioteca (confirmado) sem apagar wav2 do disco
            interaction.ConfirmResult = true;
            await vm.RemoveTrackFromLibraryAsync(betaVm);
            Assert.Single(vm.DisplayedTracks);
            Assert.True(File.Exists(wav2));

            // Excluir Setlist
            await vm.DeleteSetlistAsync(vm.Setlists[0].Id);
            Assert.Empty(vm.Setlists);
        }
        finally
        {
            await db.DisposeAsync();
        }
    }

    [Fact]
    public async Task Tuning_PerSongAndPerAlbum_ShowsVariableAndFilters()
    {
        var db = new TempSqliteDatabase();
        await db.InitializeAsync();
        try
        {
            var trackRepo = new SqliteTrackRepository(db.ConnectionFactory);
            var setlistRepo = new SqliteSetlistRepository(db.ConnectionFactory);
            var hasher = new Sha256FileHasher();
            var interaction = new FakeUserInteractionService();
            var engine = new Moq.Mock<IAudioEngine>();
            var player = new PlayerViewModel(engine.Object);
            var vm = new LibraryViewModel(trackRepo, setlistRepo,
                new TrackImportService(trackRepo, new TagLibAudioMetadataReader(), hasher),
                new LibraryIntegrityService(trackRepo, hasher), interaction, player);
            await vm.LoadAsync();

            // Três músicas do mesmo álbum (WAV sem tags: artista/álbum "desconhecidos").
            var paths = new[] { "A", "B", "C" }.Select((n, i) =>
            {
                var p = Path.Combine(_tempDir, n + ".wav");
                TestWavGenerator.CreateSilentWav(p, 300 + i * 100);
                return p;
            }).ToList();
            interaction.NextImportPaths = paths;
            await vm.ImportTrackAsync();
            Assert.Equal(3, vm.DisplayedTracks.Count);
            var album = Assert.Single(vm.Albums);
            Assert.False(album.HasTuningDisplay);

            // Filtro começa em "Todas", com "Sem afinação" e nenhuma afinação usada ainda.
            Assert.Equal([TuningFilterKind.All, TuningFilterKind.None], vm.TuningFilterOptions.Select(o => o.Kind));

            // Música tocando recebe a afinação nova sem recarregar o áudio.
            var a = vm.DisplayedTracks.Single(t => t.Title == "A");
            await player.PlayTrackAsync(a.Track);

            // BPM pelo botão direito: cancelar não muda nada; confirmar grava e avisa o player.
            await vm.SetTrackBpmInteractiveAsync(a);
            Assert.Null(player.CurrentTrack!.Bpm);
            interaction.BpmEditor = editor =>
            {
                editor.BpmText = "132,5";
                editor.CountInMode = CountInMode.Always;
                return true;
            };
            await vm.SetTrackBpmInteractiveAsync(a);
            Assert.Equal((132.5, CountInMode.Always), (player.CurrentTrack!.Bpm, player.CurrentTrack.CountInMode));
            Assert.Equal(132.5, (await trackRepo.GetByFilePathAsync(paths[0]))!.Bpm);
            interaction.BpmEditor = null;

            // Álbum inteiro em Drop D.
            interaction.NextTuning = new TuningChoice("drop d");
            await vm.SetAlbumTuningInteractiveAsync(vm.Albums[0]);
            Assert.Empty(interaction.TuningQuestions[0].Suggestions); // ainda nenhuma personalizada usada
            Assert.All(vm.DisplayedTracks, t => Assert.Equal("Drop D", t.Tuning)); // nome padronizado
            Assert.Equal("Drop D", vm.Albums[0].TuningDisplay);
            Assert.Equal("Drop D", player.Tuning);

            // Uma música em outra afinação: o álbum vira "Variável".
            interaction.NextTuning = new TuningChoice("Eb Standard");
            await vm.SetTrackTuningInteractiveAsync(vm.DisplayedTracks.Single(t => t.Title == "B"));
            Assert.Equal(TuningSummaryKind.Variable, vm.Albums[0].TuningSummary.Kind);
            Assert.Equal(Loc.T("Tuning_Variable"), vm.Albums[0].TuningDisplay);
            Assert.Equal(Loc.T("Tuning_Variable"), vm.ArtistGroups[0].Albums[0].TuningDisplay);

            // Ao reabrir o diálogo do álbum "Variável", o campo vem vazio.
            interaction.NextTuning = null; // cancelar não muda nada
            await vm.SetAlbumTuningInteractiveAsync(vm.Albums[0]);
            Assert.Null(interaction.TuningQuestions[^1].Current);
            Assert.Equal(Loc.T("Tuning_Variable"), vm.Albums[0].TuningDisplay);

            // Filtro: as afinações usadas aparecem (comuns na ordem da lista).
            Assert.Equal(["Eb Standard", "Drop D"], vm.TuningFilterOptions.Where(o => o.Kind == TuningFilterKind.Tuning).Select(o => o.DisplayName));
            vm.SelectedTuningFilter = vm.TuningFilterOptions.Single(o => o.Tuning == "Drop D");
            Assert.Equal(["A", "C"], vm.DisplayedTracks.Select(t => t.Title).OrderBy(t => t));
            Assert.Equal(2, vm.Albums[0].Tracks.Count);
            Assert.Equal(Loc.T("Tuning_Variable"), vm.Albums[0].TuningDisplay); // o resumo considera o álbum todo
            Assert.True(vm.IsTuningFilterActive);

            // "Sem afinação" na música C: some do filtro Drop D.
            interaction.NextTuning = new TuningChoice(null);
            await vm.SetTrackTuningInteractiveAsync(vm.DisplayedTracks.Single(t => t.Title == "C"));
            Assert.Equal(["A"], vm.DisplayedTracks.Select(t => t.Title));
            Assert.Null((await trackRepo.GetByFilePathAsync(paths[2]))!.Tuning);

            vm.SelectedTuningFilter = vm.TuningFilterOptions.Single(o => o.Kind == TuningFilterKind.None);
            Assert.Equal(["C"], vm.DisplayedTracks.Select(t => t.Title));

            // Afinação longa demais: erro, nada muda.
            interaction.NextTuning = new TuningChoice(new string('x', 41));
            await vm.SetTrackTuningInteractiveAsync(vm.DisplayedTracks[0]);
            Assert.Single(interaction.Errors);
            Assert.Null((await trackRepo.GetByFilePathAsync(paths[2]))!.Tuning);

            // Na setlist o filtro some (todas as músicas ficam visíveis para reordenar).
            await vm.CreateSetlistByNameAsync("Show");
            vm.SelectedSetlist = vm.Setlists[0];
            Assert.False(vm.IsTuningFilterVisible);
        }
        finally
        {
            await db.DisposeAsync();
        }
    }

    [Fact]
    public async Task SetlistMenu_PresetMapByName_IsOptionalAndReachesThePlayer()
    {
        var db = new TempSqliteDatabase();
        await db.InitializeAsync();
        try
        {
            var trackRepo = new SqliteTrackRepository(db.ConnectionFactory);
            var setlistRepo = new SqliteSetlistRepository(db.ConnectionFactory);
            var mapRepo = new SqlitePresetMapRepository(db.ConnectionFactory);
            var hasher = new Sha256FileHasher();
            var interaction = new FakeUserInteractionService();
            var player = new PlayerViewModel(new Moq.Mock<IAudioEngine>().Object);
            var vm = new LibraryViewModel(trackRepo, setlistRepo,
                new TrackImportService(trackRepo, new TagLibAudioMetadataReader(), hasher),
                new LibraryIntegrityService(trackRepo, hasher), interaction, player,
                presetMapRepository: mapRepo);
            await vm.LoadAsync();

            var wav = Path.Combine(_tempDir, "Song.wav");
            TestWavGenerator.CreateSilentWav(wav, 300);
            interaction.NextImportPath = wav;
            await vm.ImportTrackAsync();
            var song = vm.DisplayedTracks[0].Track;
            await mapRepo.CreateAsync(song.Id, "Solo");
            await vm.CreateSetlistByNameAsync("Show");
            var show = vm.Setlists[0];

            // Opções: "cada música" + os nomes de mapas da biblioteca.
            interaction.NextChoice = 2; // "Solo"
            await vm.SetSetlistPresetMapAsync(show);
            Assert.Equal(Loc.T("Setlist_PresetMapEachSong"), interaction.ChoiceQuestions[0][0]);
            Assert.Equal("Solo", interaction.ChoiceQuestions[0][2]);
            Assert.Equal("Solo", show.PresetMapName);
            Assert.Equal("Solo", (await setlistRepo.GetByIdAsync(show.Id))!.PresetMapName);

            // Tocar da setlist leva o nome para o player; tocar fora dela, não.
            vm.SelectedSetlist = show;
            await vm.AddTrackToSetlistAsync(show.Id, song.Id);
            vm.PlayTrackCommand.Execute(vm.DisplayedTracks[0]);
            Assert.Equal("Solo", player.QueuePresetMapName);

            // Cancelar não muda; "cada música" limpa (e vale na hora para a setlist que está tocando).
            interaction.NextChoice = null;
            await vm.SetSetlistPresetMapAsync(show);
            Assert.Equal("Solo", show.PresetMapName);
            interaction.NextChoice = 0;
            await vm.SetSetlistPresetMapAsync(show);
            Assert.Null(show.PresetMapName);
            Assert.Null(player.QueuePresetMapName);
            Assert.Null((await setlistRepo.GetByIdAsync(show.Id))!.PresetMapName);
        }
        finally
        {
            await db.DisposeAsync();
        }
    }

    [Fact]
    public async Task SetlistMenu_ChoosesBackingStart_RenamesAndDeletesTheClickedSetlist()
    {
        var db = new TempSqliteDatabase();
        await db.InitializeAsync();
        try
        {
            var trackRepo = new SqliteTrackRepository(db.ConnectionFactory);
            var setlistRepo = new SqliteSetlistRepository(db.ConnectionFactory);
            var hasher = new Sha256FileHasher();
            var interaction = new FakeUserInteractionService();
            var player = new PlayerViewModel(new Moq.Mock<IAudioEngine>().Object);
            var vm = new LibraryViewModel(trackRepo, setlistRepo,
                new TrackImportService(trackRepo, new TagLibAudioMetadataReader(), hasher),
                new LibraryIntegrityService(trackRepo, hasher), interaction, player)
            {
                DefaultBackingMode = AudioSourceMode.Backing
            };
            await vm.LoadAsync();

            var wav = Path.Combine(_tempDir, "Song.wav");
            TestWavGenerator.CreateSilentWav(wav, 300);
            interaction.NextImportPath = wav;
            await vm.ImportTrackAsync();
            await vm.CreateSetlistByNameAsync("Ensaio");
            await vm.CreateSetlistByNameAsync("Show");
            var show = vm.Setlists.Single(s => s.Name == "Show");

            // Sem escolha própria: o menu marca a opção das Configurações.
            Assert.Null(show.BackingStartMode);
            Assert.True(show.StartsOnBacking);
            vm.DefaultBackingMode = AudioSourceMode.Original;
            Assert.True(show.StartsOnOriginal);
            vm.DefaultBackingMode = AudioSourceMode.Backing;

            // Escolha da setlist: salva no banco e marcada no menu.
            await vm.SetSetlistBackingStartAsync(show, AudioSourceMode.Original);
            Assert.True(show.StartsOnOriginal);
            Assert.Equal(AudioSourceMode.Original, (await setlistRepo.GetByIdAsync(show.Id))!.BackingStartMode);

            // Tocar da setlist leva a escolha para o player.
            vm.SelectedSetlist = show;
            await vm.AddTrackToSetlistAsync(show.Id, (await trackRepo.GetByFilePathAsync(wav))!.Id);
            Assert.Single(vm.DisplayedTracks);
            vm.PlayTrackCommand.Execute(vm.DisplayedTracks[0]);
            Assert.Equal(AudioSourceMode.Original, player.QueueBackingStartMode);

            // Mudar enquanto toca vale a partir da próxima música.
            await vm.SetSetlistBackingStartAsync(show, AudioSourceMode.Backing);
            Assert.Equal(AudioSourceMode.Backing, player.QueueBackingStartMode);

            // Renomear pelo menu: age na setlist clicada e mantém a escolha.
            var ensaio = vm.Setlists.Single(s => s.Name == "Ensaio");
            Assert.True(vm.RenameSetlistCommand.CanExecute(ensaio));
            await vm.SetSetlistBackingStartAsync(ensaio, AudioSourceMode.Original);
            interaction.NextPromptText = "Ensaio geral";
            await vm.RenameSelectedSetlistAsync(ensaio);
            var renamed = vm.Setlists.Single(s => s.Name == "Ensaio geral");
            Assert.Equal(AudioSourceMode.Original, renamed.BackingStartMode);
            Assert.Equal(AudioSourceMode.Original, (await setlistRepo.GetByIdAsync(ensaio.Id))!.BackingStartMode);

            // Excluir pelo menu: só a setlist clicada.
            await vm.DeleteSelectedSetlistAsync(renamed);
            Assert.Equal(["Show"], vm.Setlists.Select(s => s.Name));
            Assert.Null(await setlistRepo.GetByIdAsync(ensaio.Id));
        }
        finally
        {
            await db.DisposeAsync();
        }
    }

    [Fact]
    public async Task MoveTrackInSetlistToIndexAsync_ReordersAndPersists()
    {
        var db = new TempSqliteDatabase();
        await db.InitializeAsync();
        try
        {
            var trackRepo = new SqliteTrackRepository(db.ConnectionFactory);
            var setlistRepo = new SqliteSetlistRepository(db.ConnectionFactory);
            var hasher = new Sha256FileHasher();
            var interaction = new FakeUserInteractionService();
            var vm = new LibraryViewModel(trackRepo, setlistRepo,
                new TrackImportService(trackRepo, new TagLibAudioMetadataReader(), hasher),
                new LibraryIntegrityService(trackRepo, hasher), interaction,
                new PlayerViewModel(new Moq.Mock<IAudioEngine>().Object));
            await vm.LoadAsync();

            var names = new[] { "A", "B", "C", "D" };
            var paths = names.Select((n, i) => { var p = Path.Combine(_tempDir, n + ".wav"); TestWavGenerator.CreateSilentWav(p, 300 + i * 100); return p; }).ToList();
            interaction.NextImportPaths = paths;
            await vm.ImportTrackAsync();

            await vm.CreateSetlistByNameAsync("Show");
            vm.SelectedSetlist = vm.Setlists[0];
            foreach (var p in paths)
                await vm.AddTrackToSetlistAsync(vm.SelectedSetlist.Id, (await trackRepo.GetByFilePathAsync(p))!.Id);
            string[] Order() => vm.DisplayedTracks.Select(t => t.Title).ToArray();
            Assert.Equal(["A", "B", "C", "D"], Order());

            await vm.MoveTrackInSetlistToIndexAsync(vm.DisplayedTracks[0], 3); // A → fim
            Assert.Equal(["B", "C", "D", "A"], Order());

            await vm.MoveTrackInSetlistToIndexAsync(vm.DisplayedTracks[2], 0); // D → topo
            Assert.Equal(["D", "B", "C", "A"], Order());

            // Índices inválidos são ignorados
            await vm.MoveTrackInSetlistToIndexAsync(vm.DisplayedTracks[0], 9);
            await vm.MoveTrackInSetlistToIndexAsync(vm.DisplayedTracks[0], -1);
            Assert.Equal(["D", "B", "C", "A"], Order());

            // A ordem ficou gravada no banco
            var saved = await setlistRepo.GetTracksAsync(vm.SelectedSetlist!.Id);
            var titles = new List<string>();
            foreach (var st in saved.OrderBy(t => t.Position))
                titles.Add((await trackRepo.GetByIdAsync(st.TrackId))!.Title);
            Assert.Equal(["D", "B", "C", "A"], titles);

            // Fora da Setlist (Todas as Músicas) não reordena
            vm.SelectAllTracksCommand.Execute(null);
            var before = Order();
            await vm.MoveTrackInSetlistToIndexAsync(vm.DisplayedTracks[0], 2);
            Assert.Equal(before, Order());
        }
        finally
        {
            await db.DisposeAsync();
        }
    }

    [Fact]
    public async Task ImportTrackAsync_MultipleFiles_ImportsAllAndReportsDuplicatesAndFailures()
    {
        var db = new TempSqliteDatabase();
        await db.InitializeAsync();
        try
        {
            var wav1 = Path.Combine(_tempDir, "Um.wav");
            var wav2 = Path.Combine(_tempDir, "Dois.wav");
            var wav3 = Path.Combine(_tempDir, "Tres.wav");
            var copyOfOne = Path.Combine(_tempDir, "Copia do Um.wav");
            var notAudio = Path.Combine(_tempDir, "notas.txt");
            TestWavGenerator.CreateSilentWav(wav1, 300);
            TestWavGenerator.CreateSilentWav(wav2, 400);
            TestWavGenerator.CreateSilentWav(wav3, 500);
            File.Copy(wav1, copyOfOne);                // mesmo conteúdo → duplicada
            await File.WriteAllTextAsync(notAudio, "x"); // formato não suportado

            var trackRepo = new SqliteTrackRepository(db.ConnectionFactory);
            var hasher = new Sha256FileHasher();
            var interaction = new FakeUserInteractionService();
            var vm = new LibraryViewModel(
                trackRepo,
                new SqliteSetlistRepository(db.ConnectionFactory),
                new TrackImportService(trackRepo, new TagLibAudioMetadataReader(), hasher),
                new LibraryIntegrityService(trackRepo, hasher),
                interaction,
                new PlayerViewModel(new Moq.Mock<IAudioEngine>().Object));
            await vm.LoadAsync();

            interaction.NextImportPaths = [wav1, wav2, copyOfOne, notAudio, wav3, wav2 /* repetido na seleção */];
            await vm.ImportTrackAsync();

            // As 3 válidas entraram, mesmo com problemas no meio do lote
            Assert.Equal(["Dois", "Tres", "Um"], vm.DisplayedTracks.Select(t => t.Title).OrderBy(t => t).ToArray());
            Assert.False(vm.IsBusy);
            Assert.Equal("3 músicas importadas · 1 já existia · 1 com erro.", vm.StatusMessage);

            // Um único aviso no final, listando o que não entrou
            var (title, message) = Assert.Single(interaction.InfoMessages);
            Assert.Equal("Importação concluída", title);
            Assert.Contains("Copia do Um.wav", message);
            Assert.Contains("notas.txt", message);

            // Lote sem problemas: nenhum aviso, só a mensagem de status
            interaction.InfoMessages.Clear();
            var wav4 = Path.Combine(_tempDir, "Quatro.wav");
            var wav5 = Path.Combine(_tempDir, "Cinco.wav");
            TestWavGenerator.CreateSilentWav(wav4, 600);
            TestWavGenerator.CreateSilentWav(wav5, 700);
            interaction.NextImportPaths = [wav4, wav5];
            await vm.ImportTrackAsync();

            Assert.Equal(5, vm.DisplayedTracks.Count);
            Assert.Empty(interaction.InfoMessages);
            Assert.Equal("2 músicas importadas.", vm.StatusMessage);

            // Seleção cancelada: nada acontece
            interaction.NextImportPaths = [];
            await vm.ImportTrackAsync();
            Assert.Equal(5, vm.DisplayedTracks.Count);
        }
        finally
        {
            await db.DisposeAsync();
        }
    }

    [Fact]
    public async Task BackingTrackMenu_LinksShowsBadgeHandlesOfflineAndRemoves()
    {
        var db = new TempSqliteDatabase();
        await db.InitializeAsync();
        try
        {
            var wav = Path.Combine(_tempDir, "Song.wav");
            var btPath = Path.Combine(_tempDir, "Song (no guitar).wav");
            var btMoved = Path.Combine(_tempDir, "moved.wav");
            var webm = Path.Combine(_tempDir, "Song.webm");
            TestWavGenerator.CreateSilentWav(wav, 300);
            TestWavGenerator.CreateSilentWav(btPath, 300);
            File.WriteAllText(webm, "x");

            var trackRepo = new SqliteTrackRepository(db.ConnectionFactory);
            var setlistRepo = new SqliteSetlistRepository(db.ConnectionFactory);
            var backingRepo = new SqliteBackingTrackRepository(db.ConnectionFactory);
            var hasher = new Sha256FileHasher();
            var backingService = new BackingTrackService(backingRepo, trackRepo);
            var interaction = new FakeUserInteractionService();
            var vm = new LibraryViewModel(trackRepo, setlistRepo,
                new TrackImportService(trackRepo, new TagLibAudioMetadataReader(), hasher),
                new LibraryIntegrityService(trackRepo, hasher, backingRepo), interaction,
                new PlayerViewModel(new Moq.Mock<IAudioEngine>().Object), albumArtService: null, backingService);

            interaction.NextImportPath = wav;
            await vm.ImportTrackAsync();
            var item = vm.DisplayedTracks.Single();
            Assert.False(item.HasBacking);

            // .webm: recusado com aviso de conversão, nada vinculado.
            interaction.NextBackingPath = webm;
            await vm.ManageBackingTrackAsync(item);
            Assert.Single(interaction.Errors);
            Assert.False(vm.DisplayedTracks.Single().HasBacking);

            // Vincular: selo "BT" aparece (também na visão de Artistas).
            interaction.NextBackingPath = btPath;
            await vm.ManageBackingTrackAsync(vm.DisplayedTracks.Single());
            Assert.True(vm.DisplayedTracks.Single().HasBacking);
            Assert.True(vm.ArtistGroups.Single().Albums.Single().Tracks.Single().HasBacking);
            Assert.Empty(interaction.BackingQuestions); // não tinha backing: foi direto ao arquivo

            // Arquivo some do disco → selo fica offline depois da verificação.
            File.Move(btPath, btMoved);
            await vm.VerifyIntegrityAsync();
            Assert.True(vm.DisplayedTracks.Single().IsBackingOffline);

            // Menu de novo: pergunta o que fazer, avisando que está offline; relocaliza.
            interaction.NextBackingAction = BackingTrackAction.ChangeFile;
            interaction.NextBackingPath = btMoved;
            await vm.ManageBackingTrackAsync(vm.DisplayedTracks.Single());
            Assert.Equal(("Song (no guitar).wav", true), interaction.BackingQuestions.Single());
            Assert.False(vm.DisplayedTracks.Single().IsBackingOffline);

            // Cancelar não muda nada.
            interaction.NextBackingAction = BackingTrackAction.Cancel;
            await vm.ManageBackingTrackAsync(vm.DisplayedTracks.Single());
            Assert.True(vm.DisplayedTracks.Single().HasBacking);

            // Remover o vínculo: selo some, arquivo continua no disco.
            interaction.NextBackingAction = BackingTrackAction.Remove;
            await vm.ManageBackingTrackAsync(vm.DisplayedTracks.Single());
            Assert.False(vm.DisplayedTracks.Single().HasBacking);
            Assert.True(File.Exists(btMoved));
        }
        finally
        {
            await db.DisposeAsync();
        }
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }
}
