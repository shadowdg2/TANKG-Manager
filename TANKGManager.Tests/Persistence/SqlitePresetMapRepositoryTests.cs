using System.Globalization;
using TANKGManager.Core.Exceptions;
using TANKGManager.Core.Models;
using TANKGManager.Infrastructure.Persistence;

namespace TANKGManager.Tests.Persistence;

public sealed class SqlitePresetMapRepositoryTests
{
    private static Track NewTrack(string title = "Faint") =>
        new(Guid.NewGuid(), $@"C:\M\{Guid.NewGuid():N}.mp3", Guid.NewGuid().ToString("N"), title, "LP", "Meteora", 1, 200_000, false, DateTimeOffset.UtcNow);

    private static MappingEvent Ev(Guid trackId, long ms, int bank, int position, Guid? mapId = null) =>
        new(Guid.NewGuid(), trackId, ms, MidiActionType.ProgramChange, bank, position, mapId);

    [Fact]
    public async Task Maps_CreateCopyRenameActivateAndDelete()
    {
        var db = new TempSqliteDatabase();
        await db.InitializeAsync();
        try
        {
            var tracks = new SqliteTrackRepository(db.ConnectionFactory);
            var events = new SqliteMappingRepository(db.ConnectionFactory);
            var maps = new SqlitePresetMapRepository(db.ConnectionFactory);
            var song = await tracks.AddAsync(NewTrack());

            // Sem mapa: o primeiro evento cria o mapa padrão (ativo) e entra nele.
            var first = await events.AddAsync(Ev(song.Id, 0, 1, 1));
            await events.AddAsync(Ev(song.Id, 30_000, 2, 1));
            var initial = Assert.Single(await maps.EnsureMapsAsync(song.Id));
            Assert.True(initial.IsActive);
            Assert.Equal(DatabaseInitializer.DefaultMapName, initial.Name);
            Assert.Equal(initial.Id, first.MapId);

            // Duplicar: novo mapa com cópias (Ids novos), no fim da lista e inativo.
            var solo = await maps.CreateAsync(song.Id, "  Solo ", initial.Id);
            Assert.Equal("Solo", solo.Name);
            var soloEvents = await events.GetByMapIdAsync(solo.Id);
            Assert.Equal([0L, 30_000L], soloEvents.Select(e => e.TimestampMs));
            Assert.Empty(soloEvents.Select(e => e.Id).Intersect((await events.GetByMapIdAsync(initial.Id)).Select(e => e.Id)));

            // Mudar o Solo não mexe no original.
            await events.UpdateAsync(new MappingEvent(soloEvents[1].Id, song.Id, 30_000, MidiActionType.ProgramChange, 5, 4));
            Assert.Equal(2, (await events.GetByMapIdAsync(initial.Id))[1].Bank);
            Assert.Equal(solo.Id, (await events.GetByMapIdAsync(solo.Id))[1].MapId); // o Update mantém o mapa

            // Nome repetido (sem diferenciar maiúsculas) é recusado.
            await Assert.ThrowsAsync<DuplicateEntityException>(() => maps.CreateAsync(song.Id, "SOLO"));
            await Assert.ThrowsAsync<DuplicateEntityException>(() => maps.RenameAsync(initial.Id, "solo"));
            await Assert.ThrowsAsync<ArgumentException>(() => maps.CreateAsync(song.Id, "   "));
            await Assert.ThrowsAsync<ArgumentException>(() => maps.CreateAsync(song.Id, new string('x', 41)));

            await maps.RenameAsync(initial.Id, "Base");

            // O ativo é o que GetByTrackIdAsync (e a sincronização) usa.
            await maps.SetActiveAsync(solo.Id);
            var list = await maps.EnsureMapsAsync(song.Id);
            Assert.Equal(["Base", "Solo"], list.Select(m => m.Name));
            Assert.Equal([false, true], list.Select(m => m.IsActive));
            Assert.Equal(5, (await events.GetByTrackIdAsync(song.Id))[1].Bank);

            // Evento novo sem mapa entra no ativo (Solo).
            await events.AddAsync(Ev(song.Id, 60_000, 9, 4));
            Assert.Equal(3, (await events.GetByMapIdAsync(solo.Id)).Count);
            Assert.Equal(2, (await events.GetByMapIdAsync(initial.Id)).Count);

            // Excluir o ativo: o outro vira ativo; o último não pode ser excluído.
            await maps.DeleteAsync(solo.Id);
            Assert.Empty(await events.GetByMapIdAsync(solo.Id));
            var remaining = Assert.Single(await maps.EnsureMapsAsync(song.Id));
            Assert.True(remaining.IsActive);
            await Assert.ThrowsAsync<InvalidOperationException>(() => maps.DeleteAsync(remaining.Id));

            // Mapa novo vazio; nomes da biblioteca sem repetição.
            var other = await tracks.AddAsync(NewTrack("Numb"));
            await maps.CreateAsync(other.Id, "base");
            await maps.CreateAsync(other.Id, "Teclado");
            Assert.Equal(new[] { DatabaseInitializer.DefaultMapName, "Base", "Teclado" }.OrderBy(n => n, StringComparer.OrdinalIgnoreCase),
                await maps.GetAllNamesAsync(), StringComparer.OrdinalIgnoreCase);
            Assert.Equal(3, (await maps.EnsureMapsAsync(other.Id)).Count); // padrão criado antes dos novos

            // Apagar a música apaga os mapas e os eventos.
            await tracks.DeleteAsync(song.Id);
            Assert.Empty(await events.GetByMapIdAsync(initial.Id));
        }
        finally
        {
            await db.DisposeAsync();
        }
    }

    [Fact]
    public async Task UpgradeFromVersion5_PutsExistingPresetsInTheDefaultMap()
    {
        var db = new TempSqliteDatabase();
        try
        {
            await db.Initializer.MigrateToAsync(5);
            var songWithPresets = Guid.NewGuid();
            var songWithout = Guid.NewGuid();
            var setlistId = Guid.NewGuid();
            await using (var conn = await db.ConnectionFactory.CreateOpenConnectionAsync())
            await using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = """
                    INSERT INTO Tracks (Id, FilePath, FileHash, Title, Artist, Album, TrackNumber, DurationMs, IsOffline, AddedAt)
                    VALUES ($a, 'C:\M\a.mp3', 'ha', 'A', 'X', 'Y', 1, 1000, 0, $now),
                           ($b, 'C:\M\b.mp3', 'hb', 'B', 'X', 'Y', 2, 1000, 0, $now);
                    INSERT INTO MappingEvents (Id, TrackId, TimestampMs, ActionType, Bank, Position)
                    VALUES ($e1, $a, 0, 0, 1, 1), ($e2, $a, 5000, 0, 3, 2);
                    INSERT INTO Setlists (Id, Name, CreatedAt, BackingStartMode) VALUES ($s, 'Show', $now, NULL);
                    """;
                cmd.Parameters.AddWithValue("$a", songWithPresets.ToString());
                cmd.Parameters.AddWithValue("$b", songWithout.ToString());
                cmd.Parameters.AddWithValue("$e1", Guid.NewGuid().ToString());
                cmd.Parameters.AddWithValue("$e2", Guid.NewGuid().ToString());
                cmd.Parameters.AddWithValue("$s", setlistId.ToString());
                cmd.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
                await cmd.ExecuteNonQueryAsync();
            }

            await db.InitializeAsync();
            Assert.Equal(DatabaseInitializer.LatestSchemaVersion, await db.Initializer.GetSchemaVersionAsync());

            var maps = new SqlitePresetMapRepository(db.ConnectionFactory);
            var events = new SqliteMappingRepository(db.ConnectionFactory);
            var map = Assert.Single(await maps.EnsureMapsAsync(songWithPresets));
            Assert.True(map.IsActive);
            Assert.Equal(DatabaseInitializer.DefaultMapName, map.Name);
            Assert.Equal([(1, 1), (3, 2)], (await events.GetByMapIdAsync(map.Id)).Select(e => (e.Bank!.Value, e.Position!.Value)));
            Assert.Equal(2, (await events.GetByTrackIdAsync(songWithPresets)).Count);

            // Música sem presets ganha o mapa padrão só quando precisa.
            Assert.Single(await maps.EnsureMapsAsync(songWithout));

            var setlist = (await new SqliteSetlistRepository(db.ConnectionFactory).GetByIdAsync(setlistId))!;
            Assert.Null(setlist.PresetMapName);
            await new SqliteSetlistRepository(db.ConnectionFactory).UpdateAsync(setlist.WithPresetMapName("Base"));
            Assert.Equal("Base", (await new SqliteSetlistRepository(db.ConnectionFactory).GetByIdAsync(setlistId))!.PresetMapName);
        }
        finally
        {
            await db.DisposeAsync();
        }
    }
}
