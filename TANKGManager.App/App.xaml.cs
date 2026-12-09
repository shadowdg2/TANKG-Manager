using System.Globalization;
using System.IO;
using System.Windows;
using TANKGManager.App.Services;
using TANKGManager.Core.Services;
using TANKGManager.Core.ViewModels;
using TANKGManager.Infrastructure.Audio;
using TANKGManager.Infrastructure.Import;
using TANKGManager.Infrastructure.Library;
using TANKGManager.Infrastructure.Persistence;
using TANKGManager.Core.Localization;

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
    private Core.Repositories.IAppSettingsRepository? _settingsRepository;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        try
        {
            var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var databasePath = Path.Combine(localAppData, "TANKGManager", "library.db");

            // Preferências do usuário (cor de destaque): carregadas ANTES de abrir a janela,
            // para o app já nascer com a cor escolhida.
            var settingsRepository = new JsonAppSettingsRepository(Path.Combine(localAppData, "TANKGManager", "settings.json"));
            var savedSettings = await settingsRepository.LoadAsync();

            // Idioma: o escolhido nas Configurações ou, sem escolha, o do Windows.
            Loc.SetLanguage(Loc.ResolveLanguage(savedSettings.Language, CultureInfo.CurrentUICulture));

            var connectionFactory = SqliteConnectionFactory.FromFilePath(databasePath);
            var initializer = new DatabaseInitializer(connectionFactory);
            await initializer.InitializeAsync();

            var trackRepository = new SqliteTrackRepository(connectionFactory);
            var setlistRepository = new SqliteSetlistRepository(connectionFactory);
            var metadataReader = new TagLibAudioMetadataReader();
            var fileHasher = new Sha256FileHasher();
            var importService = new TrackImportService(trackRepository, metadataReader, fileHasher);
            var backingTrackRepository = new SqliteBackingTrackRepository(connectionFactory);
            var integrityService = new LibraryIntegrityService(trackRepository, fileHasher, backingTrackRepository);
            var backingTrackService = new BackingTrackService(backingTrackRepository, trackRepository);
            var interactionService = new WpfUserInteractionService();

            _audioEngine = new NAudioEngine();
            var albumArtService = new TagLibAlbumArtService(Path.Combine(localAppData, "TANKGManager", "covers"));
            _playerViewModel = new PlayerViewModel(_audioEngine, albumArtService, backingTrackService)
            {
                Volume = (float)savedSettings.Volume // volume da última sessão
            };

            // Cor de destaque e modo bit-perfect salvos (aplicados antes de abrir a janela)
            var settingsViewModel = new SettingsViewModel(settingsRepository, new WpfThemeService(), _audioEngine);
            var player = _playerViewModel;
            settingsViewModel.Player = player; // saída de áudio fica nas Configurações › Áudio
            settingsViewModel.SettingsApplied += (_, s) =>
            {
                player.DefaultBackingMode = s.BackingStartMode;
                player.CountInOptions = s.CountInOrDefault; // contagem antes do play (8B)
                player.ShowBpm = s.ShowBpm;
            };
            // Interruptor do clique no player: grava na hora nas Configurações.
            player.CountInEnabledChanged += (_, on) => _ = settingsViewModel.SetCountInEnabledAsync(on);
            await settingsViewModel.InitializeAsync();
            _settingsRepository = settingsRepository;
            _midiService = new NAudioMidiService();
            _midiViewModel = new MidiViewModel(_midiService);
            // Memoriza a interface MIDI a cada conexão bem-sucedida (manual ou automática).
            _midiViewModel.DeviceConnected += async (_, name) =>
            {
                try { await settingsRepository.UpdateAsync(s => s with { MidiDeviceName = name }); }
                catch (Exception) { /* preferência não crítica */ }
            };

            var mappingRepository = new SqliteMappingRepository(connectionFactory);
            var syncEngine = new SyncEngine(_midiService, mappingRepository);
            var waveformService = new NAudioWaveformService();
            var presetMapRepository = new SqlitePresetMapRepository(connectionFactory);
            var syncMappingViewModel = new SyncMappingViewModel(_audioEngine, syncEngine, mappingRepository, interactionService, _playerViewModel, waveformService, presetMapRepository);
            syncMappingViewModel.Timeline.Alignment = new BackingAlignmentViewModel(_playerViewModel, new BackingAlignmentService(), interactionService);

            var libraryViewModel = new LibraryViewModel(
                trackRepository,
                setlistRepository,
                importService,
                integrityService,
                interactionService,
                _playerViewModel,
                albumArtService,
                backingTrackService,
                presetMapRepository,
                new BpmDetectionService())
            {
                DefaultBackingMode = settingsViewModel.BackingStartMode // marca o menu das setlists
            };
            settingsViewModel.SettingsApplied += (_, s) => libraryViewModel.DefaultBackingMode = s.BackingStartMode;

            // Zoom da grade de álbuns: lido ao abrir; gravado quando o slider para de mexer
            // (espera curta para não gravar o arquivo a cada passo do arraste).
            libraryViewModel.LoadAlbumZoom(savedSettings.AlbumZoom);
            CancellationTokenSource? albumZoomSave = null;
            libraryViewModel.AlbumZoomChanged += async (_, zoom) =>
            {
                albumZoomSave?.Cancel();
                var cts = albumZoomSave = new CancellationTokenSource();
                try
                {
                    await Task.Delay(400, cts.Token);
                    await settingsRepository.UpdateAsync(s => s with { AlbumZoom = zoom });
                }
                catch (Exception) { /* cancelado por um passo seguinte, ou preferência não crítica */ }
            };

            var mainWindow = new MainWindow
            {
                DataContext = libraryViewModel,
                MidiViewModel = _midiViewModel, // Injeção extra para a UI
                SyncMappingViewModel = syncMappingViewModel,
                SettingsViewModel = settingsViewModel
            };
            MainWindow = mainWindow;

            // Troca de idioma nas Configurações: os textos do XAML se atualizam sozinhos;
            // aqui relemos os textos montados nos ViewModels.
            Loc.LanguageChanged += (_, _) =>
            {
                libraryViewModel.RefreshLocalizedText();
                _playerViewModel.RefreshAllBindings();
                syncMappingViewModel.RefreshAllBindings();
                syncMappingViewModel.Timeline.RefreshLocalizedText();
                _midiViewModel.RefreshLocalizedText();
                settingsViewModel.RefreshAllBindings();
            };
            mainWindow.Show();

            // Conecta a USB-MIDI automaticamente (a última usada ou a TANK-G).
            _midiViewModel.AutoConnect(savedSettings.MidiDeviceName);

            await libraryViewModel.VerifyIntegrityAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                Loc.T("Dlg_StartupErrorText", ex.Message),
                Loc.T("Dlg_StartupErrorTitle"),
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(-1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        // Guarda o volume para a próxima sessão. Task.Run evita travar a thread da UI
        // (o await interno tentaria voltar para ela enquanto ela espera aqui).
        if (_settingsRepository is not null && _playerViewModel is not null)
        {
            var volume = (double)_playerViewModel.Volume;
            try
            {
                Task.Run(() => _settingsRepository.UpdateAsync(s => s with { Volume = volume })).Wait(TimeSpan.FromSeconds(3));
            }
            catch (Exception)
            {
                // Falha ao salvar o volume não deve impedir o fechamento.
            }
        }

        _playerViewModel?.Dispose();
        _audioEngine?.Dispose();
        _midiViewModel?.Dispose();
        _midiService?.Dispose();
        base.OnExit(e);
    }
}

