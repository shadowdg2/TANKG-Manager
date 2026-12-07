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

        public IReadOnlyList<string> PickAudioFilesToImport() =>
            NextImportPaths ?? (NextImportPath is null ? [] : [NextImportPath]);
        public string? PickAudioFileToRelink(string trackTitle) => NextRelinkPath;
        public string? PromptForText(string title, string message, string initialValue = "") => NextPromptText;
        public SetlistItemViewModel? PickSetlist(IReadOnlyList<SetlistItemViewModel> setlists, string trackTitle) =>
            SetlistPicker?.Invoke(setlists) ?? setlists.FirstOrDefault();
        public bool Confirm(string title, string message) => ConfirmResult;
        public void ShowInfo(string title, string message) => InfoMessages.Add((title, message));
        public void ShowError(string title, string message) { }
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

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }
}
