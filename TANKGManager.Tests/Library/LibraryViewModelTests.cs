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
        public string? NextRelinkPath { get; set; }
        public string? NextPromptText { get; set; }
        public bool ConfirmResult { get; set; } = true;
        public Func<IReadOnlyList<SetlistItemViewModel>, SetlistItemViewModel?>? SetlistPicker { get; set; }
        public (int Bank, int Position)? NextBankPosition { get; set; }

        public string? PickAudioFileToImport() => NextImportPath;
        public string? PickAudioFileToRelink(string trackTitle) => NextRelinkPath;
        public string? PromptForText(string title, string message, string initialValue = "") => NextPromptText;
        public SetlistItemViewModel? PickSetlist(IReadOnlyList<SetlistItemViewModel> setlists, string trackTitle) =>
            SetlistPicker?.Invoke(setlists) ?? setlists.FirstOrDefault();
        public bool Confirm(string title, string message) => ConfirmResult;
        public void ShowInfo(string title, string message) { }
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

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }
}
