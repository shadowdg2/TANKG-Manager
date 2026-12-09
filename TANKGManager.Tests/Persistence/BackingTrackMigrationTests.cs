using System.Globalization;
using TANKGManager.Core.Models;
using TANKGManager.Infrastructure.Persistence;

namespace TANKGManager.Tests.Persistence;

/// <summary>
/// Migração 1 → 2 (tabela BackingTracks): um banco da versão 1.0 precisa ser atualizado
/// sem perder músicas, setlists e mapeamentos, e a cascata deve funcionar.
/// </summary>
public sealed class BackingTrackMigrationTests
{
    [Fact]
    public async Task UpgradeFromVersion1_PreservesExistingDataAndAddsBackingTracks()
    {
        var db = new TempSqliteDatabase();
        try
        {
            // Banco "antigo": só a migração 1, como estava na versão 1.0.1 do app.
            await db.Initializer.MigrateToAsync(1);
            Assert.Equal(1, await db.Initializer.GetSchemaVersionAsync());
            Assert.False(await TableExistsAsync(db, "BackingTracks"));

            var trackRepo = new SqliteTrackRepository(db.ConnectionFactory);
            var setlistRepo = new SqliteSetlistRepository(db.ConnectionFactory);
            var mappingRepo = new SqliteMappingRepository(db.ConnectionFactory);

            var addedAt = DateTimeOffset.Parse("2026-11-01T10:00:00.0000000-03:00", CultureInfo.InvariantCulture);
            var track = new Track(Guid.NewGuid(), @"C:\Music\Antiga.mp3", "hash-antiga", "Antiga", "Banda", "Disco", 3, 200_000, false, addedAt);
            await AddLegacyTrackAsync(db, track);
            // Setlist gravada como na 1.0 (sem as colunas que vieram depois).
            var setlist = new Setlist(Guid.NewGuid(), "Show", addedAt);
            await using (var conn = await db.ConnectionFactory.CreateOpenConnectionAsync())
            await using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "INSERT INTO Setlists (Id, Name, CreatedAt) VALUES ($id, $name, $createdAt);";
                cmd.Parameters.AddWithValue("$id", setlist.Id.ToString());
                cmd.Parameters.AddWithValue("$name", setlist.Name);
                cmd.Parameters.AddWithValue("$createdAt", addedAt.ToString("O", CultureInfo.InvariantCulture));
                await cmd.ExecuteNonQueryAsync();
            }
            await setlistRepo.AddTrackAsync(setlist.Id, track.Id);
            var mapping = new MappingEvent(Guid.NewGuid(), track.Id, 42_000, MidiActionType.ProgramChange, 3, 2);
            // Preset gravado como na 1.0 (sem mapa de presets).
            await using (var conn = await db.ConnectionFactory.CreateOpenConnectionAsync())
            await using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = """
                    INSERT INTO MappingEvents (Id, TrackId, TimestampMs, ActionType, Bank, Position)
                    VALUES ($id, $trackId, $ms, $action, $bank, $position);
                    """;
                cmd.Parameters.AddWithValue("$id", mapping.Id.ToString());
                cmd.Parameters.AddWithValue("$trackId", track.Id.ToString());
                cmd.Parameters.AddWithValue("$ms", mapping.TimestampMs);
                cmd.Parameters.AddWithValue("$action", (int)mapping.ActionType);
                cmd.Parameters.AddWithValue("$bank", mapping.Bank!.Value);
                cmd.Parameters.AddWithValue("$position", mapping.Position!.Value);
                await cmd.ExecuteNonQueryAsync();
            }

            // Atualização (o que o app faz ao abrir).
            await db.InitializeAsync();
            Assert.Equal(DatabaseInitializer.LatestSchemaVersion, await db.Initializer.GetSchemaVersionAsync());
            Assert.True(await TableExistsAsync(db, "BackingTracks"));

            // Dados antigos intactos.
            var reloaded = await trackRepo.GetByIdAsync(track.Id);
            Assert.NotNull(reloaded);
            Assert.Equal(track.FilePath, reloaded!.FilePath);
            Assert.Equal(track.FileHash, reloaded.FileHash);
            Assert.Equal(track.Title, reloaded.Title);
            Assert.Equal(track.TrackNumber, reloaded.TrackNumber);
            Assert.Equal(track.DurationMs, reloaded.DurationMs);
            Assert.Equal(track.AddedAt, reloaded.AddedAt);

            var setlistTracks = await setlistRepo.GetTracksAsync(setlist.Id);
            Assert.Single(setlistTracks);
            Assert.Equal(track.Id, setlistTracks[0].TrackId);

            var mappings = await mappingRepo.GetByTrackIdAsync(track.Id);
            Assert.Single(mappings);
            Assert.Equal(42_000, mappings[0].TimestampMs);
            Assert.Equal(mapping.ProgramNumber, mappings[0].ProgramNumber);

            // A tabela nova já funciona com a música antiga.
            var backingRepo = new SqliteBackingTrackRepository(db.ConnectionFactory);
            await backingRepo.AddAsync(BackingTrack.CreateNew(track.Id, @"C:\Music\Antiga (sem guitarra).m4a", DateTimeOffset.UtcNow));
            Assert.Single(await backingRepo.GetByTrackIdAsync(track.Id));

            // Rodar de novo não muda nada (idempotente).
            await db.InitializeAsync();
            Assert.Equal(DatabaseInitializer.LatestSchemaVersion, await db.Initializer.GetSchemaVersionAsync());
            Assert.Single(await backingRepo.GetByTrackIdAsync(track.Id));
        }
        finally
        {
            await db.DisposeAsync();
        }
    }

    [Fact]
    public async Task DeletingTrack_CascadesToBackingTracks_OnlyForThatTrack()
    {
        var db = new TempSqliteDatabase();
        try
        {
            await db.InitializeAsync();
            var trackRepo = new SqliteTrackRepository(db.ConnectionFactory);
            var backingRepo = new SqliteBackingTrackRepository(db.ConnectionFactory);

            var song1 = new Track(Guid.NewGuid(), @"C:\Music\S1.mp3", "h1", "S1", "A", "B", 1, 1_000, false, DateTimeOffset.UtcNow);
            var song2 = new Track(Guid.NewGuid(), @"C:\Music\S2.mp3", "h2", "S2", "A", "B", 2, 1_000, false, DateTimeOffset.UtcNow);
            await trackRepo.AddAsync(song1);
            await trackRepo.AddAsync(song2);

            await backingRepo.AddAsync(BackingTrack.CreateNew(song1.Id, @"C:\BT\S1-a.mp3", DateTimeOffset.UtcNow));
            await backingRepo.AddAsync(BackingTrack.CreateNew(song1.Id, @"C:\BT\S1-b.mp3", DateTimeOffset.UtcNow));
            var keep = await backingRepo.AddAsync(BackingTrack.CreateNew(song2.Id, @"C:\BT\S2.mp3", DateTimeOffset.UtcNow));

            await trackRepo.DeleteAsync(song1.Id);

            Assert.Empty(await backingRepo.GetByTrackIdAsync(song1.Id));
            var all = await backingRepo.GetAllAsync();
            Assert.Single(all);
            Assert.Equal(keep.Id, all[0].Id);
        }
        finally
        {
            await db.DisposeAsync();
        }
    }

    [Fact]
    public async Task UpgradeFromVersion2_KeepsOffsetsAndMarksSavedOriginalChoicesAsChosen()
    {
        var db = new TempSqliteDatabase();
        try
        {
            // Banco da 6A/6B/6C (versão 2): uma música em Original (só pode ter sido escolha do
            // usuário) e outra em Backing (o padrão).
            await db.Initializer.MigrateToAsync(2);
            var trackRepo = new SqliteTrackRepository(db.ConnectionFactory);
            var faint = await AddLegacyTrackAsync(db, new Track(Guid.NewGuid(), @"C:\M\Faint.mp3", "h1", "Faint", "LP", "Meteora", 1, 1_000, false, DateTimeOffset.UtcNow));
            var numb = await AddLegacyTrackAsync(db, new Track(Guid.NewGuid(), @"C:\M\Numb.mp3", "h2", "Numb", "LP", "Meteora", 2, 1_000, false, DateTimeOffset.UtcNow));
            var faintBt = Guid.NewGuid();
            var numbBt = Guid.NewGuid();

            await using (var conn = await db.ConnectionFactory.CreateOpenConnectionAsync())
            await using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = """
                    INSERT INTO BackingTracks (Id, TrackId, FilePath, OffsetMs, Volume, PreferredMode, IsOffline, AddedAt)
                    VALUES ($a, $ta, 'C:\BT\Faint.mp3', 430, 0.8, 0, 0, '2026-12-07T20:23:36.0000000-03:00'),
                           ($b, $tb, 'C:\BT\Numb.mp3', -120, 1.0, 1, 0, '2026-12-07T20:30:00.0000000-03:00');
                    """;
                cmd.Parameters.AddWithValue("$a", faintBt.ToString());
                cmd.Parameters.AddWithValue("$ta", faint.Id.ToString());
                cmd.Parameters.AddWithValue("$b", numbBt.ToString());
                cmd.Parameters.AddWithValue("$tb", numb.Id.ToString());
                await cmd.ExecuteNonQueryAsync();
            }

            await db.InitializeAsync();
            Assert.Equal(DatabaseInitializer.LatestSchemaVersion, await db.Initializer.GetSchemaVersionAsync());

            var repo = new SqliteBackingTrackRepository(db.ConnectionFactory);
            var faintLoaded = (await repo.GetByIdAsync(faintBt))!;
            Assert.Equal(430, faintLoaded.OffsetMs);
            Assert.Equal(0.8f, faintLoaded.Volume);
            Assert.Equal(AudioSourceMode.Original, faintLoaded.PreferredMode);
            Assert.True(faintLoaded.IsModeChosenByUser);
            Assert.Equal(AudioSourceMode.Original, faintLoaded.EffectiveMode(AudioSourceMode.Backing));

            var numbLoaded = (await repo.GetByIdAsync(numbBt))!;
            Assert.Equal(-120, numbLoaded.OffsetMs);
            Assert.False(numbLoaded.IsModeChosenByUser); // segue a preferência geral
            Assert.Equal(AudioSourceMode.Original, numbLoaded.EffectiveMode(AudioSourceMode.Original));
        }
        finally
        {
            await db.DisposeAsync();
        }
    }

    [Fact]
    public async Task UpgradeFromVersion3_KeepsBackingsAndSetlists_AndAllowsBoostAndSetlistChoice()
    {
        var db = new TempSqliteDatabase();
        try
        {
            await db.Initializer.MigrateToAsync(3);
            var trackRepo = new SqliteTrackRepository(db.ConnectionFactory);
            var song = await AddLegacyTrackAsync(db, new Track(Guid.NewGuid(), @"C:\M\Faint.mp3", "h1", "Faint", "LP", "Meteora", 1, 1_000, false, DateTimeOffset.UtcNow));
            var btId = Guid.NewGuid();
            var setlistId = Guid.NewGuid();

            await using (var conn = await db.ConnectionFactory.CreateOpenConnectionAsync())
            await using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = """
                    INSERT INTO BackingTracks (Id, TrackId, FilePath, OffsetMs, Volume, PreferredMode, IsOffline, AddedAt, ModeChosenByUser)
                    VALUES ($bt, $t, 'C:\BT\Faint.mp3', 430, 0.8, 0, 1, '2026-12-07T20:23:36.0000000-03:00', 1);
                    INSERT INTO Setlists (Id, Name, CreatedAt) VALUES ($s, 'Show', '2026-12-01T10:00:00.0000000-03:00');
                    INSERT INTO SetlistTracks (SetlistId, TrackId, Position) VALUES ($s, $t, 0);
                    """;
                cmd.Parameters.AddWithValue("$bt", btId.ToString());
                cmd.Parameters.AddWithValue("$t", song.Id.ToString());
                cmd.Parameters.AddWithValue("$s", setlistId.ToString());
                await cmd.ExecuteNonQueryAsync();
            }

            await db.InitializeAsync();
            Assert.Equal(DatabaseInitializer.LatestSchemaVersion, await db.Initializer.GetSchemaVersionAsync());

            // Backing intacta.
            var backingRepo = new SqliteBackingTrackRepository(db.ConnectionFactory);
            var loaded = (await backingRepo.GetByIdAsync(btId))!;
            Assert.Equal(430, loaded.OffsetMs);
            Assert.Equal(0.8f, loaded.Volume);
            Assert.Equal(AudioSourceMode.Original, loaded.PreferredMode);
            Assert.True(loaded.IsModeChosenByUser);
            Assert.True(loaded.IsOffline);

            // Agora aceita reforço de volume.
            await backingRepo.UpdateAsync(loaded.WithVolume(1.5f));
            Assert.Equal(1.5f, (await backingRepo.GetByIdAsync(btId))!.Volume);

            // Setlist intacta, sem escolha própria (segue as Configurações), e agora pode escolher.
            var setlistRepo = new SqliteSetlistRepository(db.ConnectionFactory);
            var setlist = (await setlistRepo.GetByIdAsync(setlistId))!;
            Assert.Equal("Show", setlist.Name);
            Assert.Null(setlist.BackingStartMode);
            Assert.Single(await setlistRepo.GetTracksAsync(setlistId));
            await setlistRepo.UpdateAsync(setlist.WithBackingStartMode(AudioSourceMode.Original));
            Assert.Equal(AudioSourceMode.Original, (await setlistRepo.GetByIdAsync(setlistId))!.BackingStartMode);

            // A cascata continua funcionando na tabela recriada.
            await trackRepo.DeleteAsync(song.Id);
            Assert.Empty(await backingRepo.GetAllAsync());
        }
        finally
        {
            await db.DisposeAsync();
        }
    }

    [Fact]
    public async Task MigrateToAsync_RejectsUnknownVersion()
    {
        var db = new TempSqliteDatabase();
        try
        {
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
                () => db.Initializer.MigrateToAsync(DatabaseInitializer.LatestSchemaVersion + 1));
        }
        finally
        {
            await db.DisposeAsync();
        }
    }

    [Fact]
    public async Task UpgradeFromVersion4_KeepsTracksAndAddsAnEmptyTuning()
    {
        var db = new TempSqliteDatabase();
        try
        {
            await db.Initializer.MigrateToAsync(4);
            var addedAt = DateTimeOffset.Parse("2026-11-01T10:00:00.0000000-03:00", CultureInfo.InvariantCulture);
            var song = await AddLegacyTrackAsync(db, new Track(Guid.NewGuid(), @"C:\M\Faint.mp3", "h1", "Faint", "LP", "Meteora", 1, 162_000, true, addedAt));

            await db.InitializeAsync();
            Assert.Equal(DatabaseInitializer.LatestSchemaVersion, await db.Initializer.GetSchemaVersionAsync());

            var trackRepo = new SqliteTrackRepository(db.ConnectionFactory);
            var loaded = (await trackRepo.GetByIdAsync(song.Id))!;
            Assert.Equal("Faint", loaded.Title);
            Assert.Equal(162_000, loaded.DurationMs);
            Assert.True(loaded.IsOffline);
            Assert.Equal(addedAt, loaded.AddedAt);
            Assert.Null(loaded.Tuning);

            await trackRepo.SetTuningAsync([song.Id], "Drop D");
            Assert.Equal("Drop D", (await trackRepo.GetByIdAsync(song.Id))!.Tuning);
        }
        finally
        {
            await db.DisposeAsync();
        }
    }

    /// <summary>Grava uma música como as versões antigas do banco (sem as colunas que vieram depois).</summary>
    private static async Task<Track> AddLegacyTrackAsync(TempSqliteDatabase db, Track track)
    {
        await using var conn = await db.ConnectionFactory.CreateOpenConnectionAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO Tracks (Id, FilePath, FileHash, Title, Artist, Album, TrackNumber, DurationMs, IsOffline, AddedAt)
            VALUES ($id, $path, $hash, $title, $artist, $album, $number, $duration, $offline, $addedAt);
            """;
        cmd.Parameters.AddWithValue("$id", track.Id.ToString());
        cmd.Parameters.AddWithValue("$path", track.FilePath);
        cmd.Parameters.AddWithValue("$hash", track.FileHash);
        cmd.Parameters.AddWithValue("$title", track.Title);
        cmd.Parameters.AddWithValue("$artist", track.Artist);
        cmd.Parameters.AddWithValue("$album", track.Album);
        cmd.Parameters.AddWithValue("$number", (object?)track.TrackNumber ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$duration", track.DurationMs);
        cmd.Parameters.AddWithValue("$offline", track.IsOffline ? 1 : 0);
        cmd.Parameters.AddWithValue("$addedAt", track.AddedAt.ToString("O", CultureInfo.InvariantCulture));
        await cmd.ExecuteNonQueryAsync();
        return track;
    }

    private static async Task<bool> TableExistsAsync(TempSqliteDatabase db, string table)
    {
        await using var connection = await db.ConnectionFactory.CreateOpenConnectionAsync();
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = $name;";
        cmd.Parameters.AddWithValue("$name", table);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync()) == 1;
    }
}
