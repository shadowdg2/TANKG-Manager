using System.Globalization;
using Moq;
using TANKGManager.Core.Models;
using TANKGManager.Core.Services;
using TANKGManager.Core.Utils;
using TANKGManager.Core.ViewModels;
using TANKGManager.Infrastructure.Persistence;
using TANKGManager.Tests.Persistence;

namespace TANKGManager.Tests.ViewModels;

/// <summary>Etapa 7D: mapa de presets que segue o tempo da backing (opção A).</summary>
public sealed class BackingPresetMapTests : IAsyncLifetime
{
    private static readonly Guid Song = Guid.NewGuid();

    private static MappingEvent Ev(long ms, int bank, int position, Guid? mapId = null) =>
        new(Guid.NewGuid(), Song, ms, MidiActionType.ProgramChange, bank, position, mapId);

    #region Contas e escolha do mapa

    [Fact]
    public void ShiftToBackingTime_KeepsStartPreset_AndMovesTheRestByTheOffset()
    {
        var map = Guid.NewGuid();
        var shifted = PresetMapMath.ShiftToBackingTime([Ev(0, 1, 1), Ev(10_000, 2, 1)], 430, map);
        Assert.Equal([(0L, 1), (10_430L, 2)], shifted.Select(e => (e.TimestampMs, e.Bank!.Value)));
        Assert.All(shifted, e => Assert.Equal(map, e.MapId));

        // Offset negativo (a backing entra depois): o que cairia antes de 00:00 vira um só preset
        // em 00:00 — o último deles, que é o que estaria valendo quando a backing começa.
        var early = PresetMapMath.ShiftToBackingTime([Ev(0, 1, 1), Ev(1_500, 2, 1), Ev(5_000, 3, 1)], -2_000, map);
        Assert.Equal([(0L, 2), (3_000L, 3)], early.Select(e => (e.TimestampMs, e.Bank!.Value)));

        Assert.Equal(1_430, PresetMapMath.ToMapTime(1_000, followsBacking: true, 430));
        Assert.Equal(0, PresetMapMath.ToMapTime(1_000, followsBacking: true, -2_000));
        Assert.Equal(1_000, PresetMapMath.ToMapTime(1_000, followsBacking: false, 430));
    }

    [Fact]
    public void ChooseForPlayback_DependsOnTheSwitch()
    {
        var main = new PresetMap(Guid.NewGuid(), Song, "Base", 0, isActive: true);
        var solo = new PresetMap(Guid.NewGuid(), Song, "Solo", 1, isActive: false);
        var backing = new PresetMap(Guid.NewGuid(), Song, "Base (backing)", 2, isActive: true, followsBacking: true, isActiveForBacking: true);
        IReadOnlyList<PresetMap> maps = [main, solo, backing];

        Assert.False(backing.IsActive); // um mapa da backing nunca é o ativo da chave Original
        Assert.Equal(["Base", "Solo"], PresetMap.CandidatesFor(maps, AudioSourceMode.Original).Select(m => m.Name));
        Assert.Same(main, PresetMap.ChooseForPlayback(maps, null, AudioSourceMode.Original));
        Assert.Same(backing, PresetMap.ChooseForPlayback(maps, null, AudioSourceMode.Backing));
        Assert.Same(solo, PresetMap.ChooseForPlayback(maps, "solo", AudioSourceMode.Backing)); // setlist pede pelo nome

        // Sem escolha para a backing: a chave em Backing usa o ativo (como antes da 7D).
        var plain = new PresetMap(backing.Id, Song, backing.Name, 2, false, followsBacking: true);
        Assert.Same(main, PresetMap.ChooseForPlayback([main, solo, plain], null, AudioSourceMode.Backing));
    }

    #endregion

    #region Banco

    [Fact]
    public async Task Repository_BackingCopy_ActiveChoicesAndDeleteRules()
    {
        var tracks = new SqliteTrackRepository(_db.ConnectionFactory);
        var song = await tracks.AddAsync(new Track(Guid.NewGuid(), @"C:\M\x.mp3", "hx", "X", "B", "A", 1, 200_000, false, DateTimeOffset.UtcNow));
        var baseMap = Assert.Single(await _maps.EnsureMapsAsync(song.Id));
        await _events.AddAsync(new MappingEvent(Guid.NewGuid(), song.Id, 0, MidiActionType.ProgramChange, 1, 1, baseMap.Id));
        await _events.AddAsync(new MappingEvent(Guid.NewGuid(), song.Id, 20_000, MidiActionType.ProgramChange, 2, 1, baseMap.Id));

        var bt = await _maps.CreateBackingCopyAsync(song.Id, "BT", baseMap.Id, 1_000);
        Assert.True(bt.FollowsBacking);
        Assert.True(bt.IsActiveForBacking);
        Assert.Equal([0L, 21_000L], (await _events.GetByMapIdAsync(bt.Id)).Select(e => e.TimestampMs));
        Assert.Equal([0L, 20_000L], (await _events.GetByTrackIdAsync(song.Id)).Select(e => e.TimestampMs)); // Original intacto

        // Duplicar um mapa da backing continua na backing e não desloca de novo.
        var copy = await _maps.CreateAsync(song.Id, "BT 2", bt.Id);
        Assert.True(copy.FollowsBacking);
        var copy2 = await _maps.CreateBackingCopyAsync(song.Id, "BT 3", bt.Id, 1_000);
        Assert.Equal([0L, 21_000L], (await _events.GetByMapIdAsync(copy2.Id)).Select(e => e.TimestampMs));

        // Mapa da backing não pode ser o escolhido da chave Original.
        await Assert.ThrowsAsync<InvalidOperationException>(() => _maps.SetActiveAsync(bt.Id, AudioSourceMode.Original));
        await _maps.SetActiveAsync(bt.Id, AudioSourceMode.Backing);
        var list = await _maps.EnsureMapsAsync(song.Id);
        Assert.Single(list, m => m.IsActiveForBacking);
        Assert.True(list.Single(m => m.Id == baseMap.Id).IsActive);

        // Excluir mapas da backing é livre; o último mapa normal não pode sair.
        await _maps.DeleteAsync(bt.Id);
        await _maps.DeleteAsync(copy.Id);
        await _maps.DeleteAsync(copy2.Id);
        await Assert.ThrowsAsync<InvalidOperationException>(() => _maps.DeleteAsync(baseMap.Id));
        Assert.DoesNotContain(await _maps.EnsureMapsAsync(song.Id), m => m.IsActiveForBacking);
    }

    [Fact]
    public async Task UpgradeFromVersion6_KeepsMapsAsNormalMaps()
    {
        var db = new TempSqliteDatabase();
        try
        {
            await db.Initializer.MigrateToAsync(6);
            var trackId = Guid.NewGuid();
            var mapId = Guid.NewGuid();
            await using (var conn = await db.ConnectionFactory.CreateOpenConnectionAsync())
            await using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = """
                    INSERT INTO Tracks (Id, FilePath, FileHash, Title, Artist, Album, TrackNumber, DurationMs, IsOffline, AddedAt)
                    VALUES ($t, 'C:\M\a.mp3', 'ha', 'A', 'X', 'Y', 1, 1000, 0, $now);
                    INSERT INTO PresetMaps (Id, TrackId, Name, SortOrder, IsActive) VALUES ($m, $t, 'Base', 0, 1);
                    INSERT INTO MappingEvents (Id, TrackId, TimestampMs, ActionType, Bank, Position, MapId)
                    VALUES ($e, $t, 0, 0, 4, 2, $m);
                    """;
                cmd.Parameters.AddWithValue("$t", trackId.ToString());
                cmd.Parameters.AddWithValue("$m", mapId.ToString());
                cmd.Parameters.AddWithValue("$e", Guid.NewGuid().ToString());
                cmd.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
                await cmd.ExecuteNonQueryAsync();
            }

            await db.InitializeAsync();
            Assert.Equal(DatabaseInitializer.LatestSchemaVersion, await db.Initializer.GetSchemaVersionAsync());
            var map = Assert.Single(await new SqlitePresetMapRepository(db.ConnectionFactory).EnsureMapsAsync(trackId));
            Assert.Equal(("Base", true, false, false), (map.Name, map.IsActive, map.FollowsBacking, map.IsActiveForBacking));
            Assert.Equal(4, Assert.Single(await new SqliteMappingRepository(db.ConnectionFactory).GetByMapIdAsync(mapId)).Bank);
        }
        finally
        {
            await db.DisposeAsync();
        }
    }

    #endregion

    #region Ponta a ponta: player com backing + sincronização + timeline

    private readonly TempSqliteDatabase _db = new();
    private readonly Mock<IMidiService> _midi = new();
    private readonly Mock<IAudioEngine> _engine = new();
    private readonly Mock<IBackingTrackService> _backingService = new();
    private readonly Mock<IUserInteractionService> _interaction = new();
    private SqliteMappingRepository _events = null!;
    private SqlitePresetMapRepository _maps = null!;
    private long _positionMs;

    public async Task InitializeAsync()
    {
        await _db.InitializeAsync();
        _events = new SqliteMappingRepository(_db.ConnectionFactory);
        _maps = new SqlitePresetMapRepository(_db.ConnectionFactory);

        var engineHasBacking = false;
        _engine.SetupGet(e => e.CurrentPositionMs).Returns(() => _positionMs);
        _engine.SetupGet(e => e.TotalDurationMs).Returns(200_000);
        _engine.SetupGet(e => e.HasBacking).Returns(() => engineHasBacking);
        _engine.Setup(e => e.LoadAsync(It.IsAny<Track>())).Returns(Task.CompletedTask);
        _engine.Setup(e => e.AttachBackingAsync(It.IsAny<BackingTrack>())).Callback(() => engineHasBacking = true).Returns(Task.CompletedTask);
        _backingService.Setup(s => s.SaveAsync(It.IsAny<BackingTrack>())).Returns(Task.CompletedTask);
    }

    public Task DisposeAsync() => _db.DisposeAsync();

    [Fact]
    public async Task BackingMap_PlaysInBackingTime_OnlyWithTheSwitchOnBacking()
    {
        var tracks = new SqliteTrackRepository(_db.ConnectionFactory);
        var song = await tracks.AddAsync(new Track(Guid.NewGuid(), @"C:\M\s.mp3", "hs", "Song", "B", "A", 1, 200_000, false, DateTimeOffset.UtcNow));
        var baseMap = Assert.Single(await _maps.EnsureMapsAsync(song.Id));
        await _maps.RenameAsync(baseMap.Id, "Base");
        await _events.AddAsync(new MappingEvent(Guid.NewGuid(), song.Id, 0, MidiActionType.ProgramChange, 1, 1, baseMap.Id));
        await _events.AddAsync(new MappingEvent(Guid.NewGuid(), song.Id, 30_000, MidiActionType.ProgramChange, 2, 1, baseMap.Id));

        // Backing 1 s adiantada (offset +1000), chave em Backing.
        var backing = new BackingTrack(Guid.NewGuid(), song.Id, @"C:\BT\s.m4a", 1_000, 1f, AudioSourceMode.Backing, false, DateTimeOffset.UtcNow);
        _backingService.Setup(s => s.GetForTrackAsync(song.Id)).ReturnsAsync(backing);

        using var player = new PlayerViewModel(_engine.Object, albumArtService: null, backingService: _backingService.Object);
        var vm = new SyncMappingViewModel(_engine.Object, new SyncEngine(_midi.Object, _events), _events, _interaction.Object, player, presetMapRepository: _maps);
        await player.PlayTrackAsync(song);
        await vm.ReloadMappingsAsync();

        // Sem mapa da backing: a chave em Backing usa a Base (comportamento de antes).
        Assert.Equal(AudioSourceMode.Backing, vm.CurrentSource);
        Assert.Equal("Base", vm.SelectedMap!.Name);
        Assert.False(vm.Timeline.FollowsBacking);

        // Criar o mapa da backing a partir da Base: tudo deslocado em +1 s.
        _interaction.Setup(i => i.PromptForText(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>())).Returns("Base BT");
        await vm.CreateBackingMapAsync();
        Assert.Equal("Base BT", vm.SelectedMap!.Name);
        Assert.True(vm.SelectedMapFollowsBacking);
        Assert.Equal([0L, 31_000L], vm.Events.Select(e => e.TimestampMs));

        // A timeline fica no tempo da backing.
        _positionMs = 29_500;
        player.UpdateProgress(); // o relógio do app faz isso a cada tick
        Assert.True(vm.Timeline.FollowsBacking);
        Assert.Equal(30_500, vm.Timeline.PositionMs);
        Assert.Equal(201_000, vm.Timeline.TotalDurationMs); // sem forma de onda: duração da original + offset

        // MIDI no tempo da backing: aos 29,5 s da original a backing está em 30,5 s → ainda 1A.
        vm.CurrentMode = SyncMode.Automatic;
        _midi.Verify(m => m.SendProgramChange(1, 1), Times.Once);
        _positionMs = 30_200; // backing em 31,2 s → 2A
        vm.UpdateSyncPosition();
        _midi.Verify(m => m.SendProgramChange(2, 1), Times.Once);

        // Marcador novo pela marcação rápida entra no tempo da backing.
        _interaction.Setup(i => i.PromptForBankAndPosition(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>())).Returns((3, 2));
        _positionMs = 60_000;
        await vm.CaptureQuickTimestampAsync();
        Assert.Contains(vm.Events, e => e.TimestampMs == 61_000 && e.Bank == 3);

        // Chave em Original: só os mapas normais, no tempo da original.
        player.SelectAudioSourceCommand.Execute("Original");
        await vm.ReloadMappingsAsync();
        Assert.Equal(AudioSourceMode.Original, vm.CurrentSource);
        Assert.Equal(["Base"], vm.Maps.Select(m => m.Name));
        Assert.False(vm.Timeline.FollowsBacking);
        player.UpdateProgress();
        Assert.Equal(60_000, vm.Timeline.PositionMs);

        // De volta para Backing: o mapa da backing escolhido volta.
        player.SelectAudioSourceCommand.Execute("Backing");
        await vm.ReloadMappingsAsync();
        Assert.Equal("Base BT", vm.SelectedMap!.Name);
        Assert.Equal(["Base", "Base BT"], vm.Maps.Select(m => m.Name));

        // Erro esperado (nome repetido) vira mensagem.
        _interaction.Setup(i => i.PromptForText(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>())).Returns("base");
        await vm.CreateBackingMapAsync();
        _interaction.Verify(i => i.ShowError(It.IsAny<string>(), It.IsAny<string>()), Times.Once);
    }

    #endregion
}
