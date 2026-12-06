using System.IO;
using System.Windows;
using TANKGManager.App.Services;
using TANKGManager.Core.Services;
using TANKGManager.Core.ViewModels;
using TANKGManager.Infrastructure.Audio;
using TANKGManager.Infrastructure.Import;
using TANKGManager.Infrastructure.Library;
using TANKGManager.Infrastructure.Persistence;

namespace TANKGManager.App;

/// <summary>
/// Ponto de entrada e composição de serviços do aplicativo WPF.
/// </summary>
public partial class App : Application
{
    private IAudioEngine? _audioEngine;
    private PlayerViewModel? _playerViewModel;
    private IMidiService? _midiService;
    private MidiViewModel? _midiViewModel;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        try
        {
            var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var databasePath = Path.Combine(localAppData, "TANKGManager", "library.db");

            var connectionFactory = SqliteConnectionFactory.FromFilePath(databasePath);
            var initializer = new DatabaseInitializer(connectionFactory);
            await initializer.InitializeAsync();

            var trackRepository = new SqliteTrackRepository(connectionFactory);
            var setlistRepository = new SqliteSetlistRepository(connectionFactory);
            var metadataReader = new TagLibAudioMetadataReader();
            var fileHasher = new Sha256FileHasher();
            var importService = new TrackImportService(trackRepository, metadataReader, fileHasher);
            var integrityService = new LibraryIntegrityService(trackRepository, fileHasher);
            var interactionService = new WpfUserInteractionService();

            _audioEngine = new NAudioEngine();
            _playerViewModel = new PlayerViewModel(_audioEngine);
            _midiService = new NAudioMidiService();
            _midiViewModel = new MidiViewModel(_midiService);

            var mappingRepository = new SqliteMappingRepository(connectionFactory);
            var syncEngine = new SyncEngine(_midiService, mappingRepository);
            var syncMappingViewModel = new SyncMappingViewModel(_audioEngine, syncEngine, mappingRepository, interactionService, _playerViewModel);

            var libraryViewModel = new LibraryViewModel(
                trackRepository,
                setlistRepository,
                importService,
                integrityService,
                interactionService,
                _playerViewModel);

            var mainWindow = new MainWindow
            {
                DataContext = libraryViewModel,
                MidiViewModel = _midiViewModel, // Injeção extra para a UI
                SyncMappingViewModel = syncMappingViewModel
            };
            MainWindow = mainWindow;
            mainWindow.Show();

            await libraryViewModel.VerifyIntegrityAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Falha ao inicializar o TANK-G Manager:\n{ex.Message}",
                "Erro de Inicialização",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(-1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _playerViewModel?.Dispose();
        _audioEngine?.Dispose();
        _midiViewModel?.Dispose();
        _midiService?.Dispose();
        base.OnExit(e);
    }
}

