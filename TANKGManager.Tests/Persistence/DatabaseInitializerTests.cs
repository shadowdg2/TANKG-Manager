using TANKGManager.Core.Models;
using TANKGManager.Infrastructure.Persistence;

namespace TANKGManager.Tests.Persistence;

public sealed class DatabaseInitializerTests
{
    [Fact]
    public async Task InitializeAsync_CreatesSchemaAndSetsUserVersion()
    {
        var db = new TempSqliteDatabase();
        try
        {
            await db.InitializeAsync();
            var version = await db.Initializer.GetSchemaVersionAsync();
            Assert.Equal(DatabaseInitializer.LatestSchemaVersion, version);
            Assert.Equal(8, version);

            // Idempotência: chamar novamente não deve falhar nem alterar versão
            await db.InitializeAsync();
            Assert.Equal(DatabaseInitializer.LatestSchemaVersion, await db.Initializer.GetSchemaVersionAsync());

            await using var connection = await db.ConnectionFactory.CreateOpenConnectionAsync();
            await using var cmd = connection.CreateCommand();
            cmd.CommandText = """
                SELECT name FROM sqlite_master
                WHERE type = 'table'
                ORDER BY name;
                """;

            var tables = new List<string>();
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                tables.Add(reader.GetString(0));
            }

            Assert.Contains("Tracks", tables);
            Assert.Contains("Setlists", tables);
            Assert.Contains("SetlistTracks", tables);
            Assert.Contains("MappingEvents", tables);
            Assert.Contains("BackingTracks", tables);
        }
        finally
        {
            await db.DisposeAsync();
        }
    }

    [Fact]
    public async Task MappingEvents_CascadesDeleteWhenTrackIsDeleted()
    {
        var db = new TempSqliteDatabase();
        try
        {
            await db.InitializeAsync();
            var trackRepo = new SqliteTrackRepository(db.ConnectionFactory);
            var track = new Track(
                Guid.NewGuid(),
                @"C:\Music\Song1.mp3",
                "hash-song-1",
                "Song 1",
                "Artist A",
                "Album 1",
                1,
                180_000,
                false,
                DateTimeOffset.UtcNow);
            await trackRepo.AddAsync(track);

            var mapping = new MappingEvent(
                Guid.NewGuid(),
                track.Id,
                timestampMs: 12_500,
                MidiActionType.ProgramChange,
                bank: 2,
                position: 3);
            Assert.Equal(6, mapping.ProgramNumber);

            await using (var conn = await db.ConnectionFactory.CreateOpenConnectionAsync())
            await using (var insertCmd = conn.CreateCommand())
            {
                insertCmd.CommandText = """
                    INSERT INTO MappingEvents (Id, TrackId, TimestampMs, ActionType, Bank, Position)
                    VALUES ($id, $trackId, $ts, $type, $bank, $pos);
                    """;
                insertCmd.Parameters.AddWithValue("$id", mapping.Id.ToString());
                insertCmd.Parameters.AddWithValue("$trackId", mapping.TrackId.ToString());
                insertCmd.Parameters.AddWithValue("$ts", mapping.TimestampMs);
                insertCmd.Parameters.AddWithValue("$type", (int)mapping.ActionType);
                insertCmd.Parameters.AddWithValue("$bank", mapping.Bank);
                insertCmd.Parameters.AddWithValue("$pos", mapping.Position);
                await insertCmd.ExecuteNonQueryAsync();
            }

            await trackRepo.DeleteAsync(track.Id);

            await using (var conn = await db.ConnectionFactory.CreateOpenConnectionAsync())
            await using (var countCmd = conn.CreateCommand())
            {
                countCmd.CommandText = "SELECT COUNT(*) FROM MappingEvents WHERE TrackId = $trackId;";
                countCmd.Parameters.AddWithValue("$trackId", track.Id.ToString());
                var count = Convert.ToInt32(await countCmd.ExecuteScalarAsync());
                Assert.Equal(0, count);
            }
        }
        finally
        {
            await db.DisposeAsync();
        }
    }
}
