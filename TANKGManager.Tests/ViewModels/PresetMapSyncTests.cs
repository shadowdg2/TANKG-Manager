using Moq;
using TANKGManager.Core.Models;
using TANKGManager.Core.Services;
using TANKGManager.Core.ViewModels;
using TANKGManager.Infrastructure.Persistence;
using TANKGManager.Tests.Persistence;

namespace TANKGManager.Tests.ViewModels;

/// <summary>
/// Vários mapas de presets por música, de ponta a ponta: banco real, SyncEngine real e MIDI simulado.
/// </summary>
public sealed class PresetMapSyncTests : IAsyncLifetime
{
    private readonly TempSqliteDatabase _db = new();
    private readonly Mock<IMidiService> _midi = new();
    private readonly Mock<IAudioEngine> _audio = new();
    private readonly Mock<IUserInteractionService> _interaction = new();
    private SqliteMappingRepository _events = null!;
    private SqlitePresetMapRepository _maps = null!;
    private PlayerViewModel _player = null!;
    private SyncMappingViewModel _vm = null!;
    private Track _song = null!;
    private PresetMap _base = null!;
    private PresetMap _solo = null!;

    public async Task InitializeAsync()
    {
        await _db.InitializeAsync();
        var tracks = new SqliteTrackRepository(_db.ConnectionFactory);
        _events = new SqliteMappingRepository(_db.ConnectionFactory);
        _maps = new SqlitePresetMapRepository(_db.ConnectionFactory);
        _song = await tracks.AddAsync(new Track(Guid.NewGuid(), @"C:\M\song.mp3", "h", "Song", "Band", "Album", 1, 200_000, false, DateTimeOffset.UtcNow));

        // "Base": 1A no começo e 2A aos 30 s. "Solo": 4C no começo.
        _base = Assert.Single(await _maps.EnsureMapsAsync(_song.Id));
        await _maps.RenameAsync(_base.Id, "Base");
        await _events.AddAsync(Ev(0, 1, 1, _base.Id));
        await _events.AddAsync(Ev(30_000, 2, 1, _base.Id));
        _solo = await _maps.CreateAsync(_song.Id, "Solo");
        await _events.AddAsync(Ev(0, 4, 3, _solo.Id));

        var engine = new SyncEngine(_midi.Object, _events);
        _player = new PlayerViewModel(new Mock<IAudioEngine>().Object);
        _vm = new SyncMappingViewModel(_audio.Object, engine, _events, _interaction.Object, _player, presetMapRepository: _maps);
    }

    public Task DisposeAsync() => _db.DisposeAsync();

    private MappingEvent Ev(long ms, int bank, int position, Guid? mapId = null) =>
        new(Guid.NewGuid(), _song.Id, ms, MidiActionType.ProgramChange, bank, position, mapId);

    private async Task OpenSongAsync()
    {
        _vm.CurrentTrack = _song;
        await _vm.ReloadMappingsAsync(); // espera a carga disparada pela troca de música
    }

    [Fact]
    public async Task OpensTheActiveMap_AndSwitchingSendsTheNewPresetAndIsSaved()
    {
        await OpenSongAsync();
        Assert.Equal(["Base", "Solo"], _vm.Maps.Select(m => m.Name));
        Assert.Equal("Base", _vm.SelectedMap!.Name);
        Assert.Equal(2, _vm.Events.Count);

        _vm.CurrentMode = SyncMode.Automatic;
        _midi.Verify(m => m.SendProgramChange(1, 1), Times.Once);

        // Trocar para o Solo no meio da música: a pedaleira vai para o preset do Solo na hora.
        await _vm.ChooseMapAsync(_vm.Maps[1]);
        Assert.Equal("Solo", _vm.SelectedMap!.Name);
        Assert.Single(_vm.Events);
        _midi.Verify(m => m.SendProgramChange(4, 3), Times.Once);
        Assert.Equal(SyncMode.Automatic, _vm.CurrentMode);

        // A escolha fica salva na música.
        Assert.True((await _maps.EnsureMapsAsync(_song.Id)).Single(m => m.Name == "Solo").IsActive);

        // Recarregar (ex.: depois de editar um marcador) continua no Solo.
        await _vm.ReloadMappingsAsync();
        Assert.Equal("Solo", _vm.SelectedMap!.Name);
    }

    [Fact]
    public async Task SetlistMapByName_WinsOnlyForSongsThatHaveIt()
    {
        _player.QueuePresetMapName = "solo";
        await OpenSongAsync();
        Assert.Equal("Solo", _vm.SelectedMap!.Name);
        Assert.True((await _maps.EnsureMapsAsync(_song.Id)).Single(m => m.Name == "Base").IsActive); // não muda a escolha da música

        // Setlist pede um nome que a música não tem: usa o ativo dela.
        _player.QueuePresetMapName = "Teclado";
        await _vm.ReloadMappingsAsync();
        // (a troca do nome dispara uma nova escolha; Reload espera e mantém o resultado)
        Assert.Equal("Base", _vm.SelectedMap!.Name);

        _player.QueuePresetMapName = null;
        await _vm.ReloadMappingsAsync();
        Assert.Equal("Base", _vm.SelectedMap!.Name);
    }

    [Fact]
    public async Task NewDuplicateRenameAndDelete_FromTheTimelineMenu()
    {
        await OpenSongAsync();

        // Duplicar a Base com o nome sugerido trocado por "Solo 2".
        _interaction.Setup(i => i.PromptForText(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>())).Returns("Solo 2");
        await _vm.CreateMapAsync(copyCurrent: true);
        Assert.Equal("Solo 2", _vm.SelectedMap!.Name);
        Assert.Equal([0L, 30_000L], _vm.Events.Select(e => e.TimestampMs));

        // Marcador novo pela timeline entra no mapa em uso.
        await _vm.Timeline.AddEventAtTimestampAsync(60_000);
        Assert.Equal(3, (await _events.GetByMapIdAsync(_vm.SelectedMap.Id)).Count);
        Assert.Equal(2, (await _events.GetByMapIdAsync(_base.Id)).Count);

        // Nome repetido vira mensagem de erro, sem exceção.
        _interaction.Setup(i => i.PromptForText(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>())).Returns("base");
        await _vm.CreateMapAsync(copyCurrent: false);
        _interaction.Verify(i => i.ShowError(It.IsAny<string>(), It.IsAny<string>()), Times.Once);
        Assert.Equal(3, _vm.Maps.Count);

        // Novo mapa vazio: o modo Automático cai para Ensaio (sem preset em 00:00).
        _vm.CurrentMode = SyncMode.Automatic;
        _interaction.Setup(i => i.PromptForText(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>())).Returns("Teclado");
        await _vm.CreateMapAsync(copyCurrent: false);
        Assert.Equal("Teclado", _vm.SelectedMap!.Name);
        Assert.Empty(_vm.Events);
        Assert.Equal(SyncMode.Rehearsal, _vm.CurrentMode);

        // Renomear.
        _interaction.Setup(i => i.PromptForText(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>())).Returns("Synth");
        await _vm.RenameMapAsync();
        Assert.Equal("Synth", _vm.SelectedMap!.Name);

        // Excluir (confirmado): volta para outro mapa; não exclui o último.
        _interaction.Setup(i => i.Confirm(It.IsAny<string>(), It.IsAny<string>())).Returns(true);
        await _vm.DeleteMapAsync();
        Assert.DoesNotContain(_vm.Maps, m => m.Name == "Synth");
        Assert.NotNull(_vm.SelectedMap);
        while (_vm.Maps.Count > 1)
            await _vm.DeleteMapAsync();
        Assert.False(_vm.DeleteMapCommand.CanExecute(null));
        await _vm.DeleteMapAsync();
        Assert.Single(_vm.Maps);
    }
}
