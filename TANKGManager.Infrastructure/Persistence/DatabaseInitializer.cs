using Microsoft.Data.Sqlite;

namespace TANKGManager.Infrastructure.Persistence;

/// <summary>
/// Responsável pela criação inicial e evolução incremental do esquema SQLite via PRAGMA user_version.
/// </summary>
public sealed class DatabaseInitializer
{
    private readonly SqliteConnectionFactory _connectionFactory;

    private static readonly IReadOnlyList<(int Version, string Sql)> Migrations =
    [
        (1, """
            CREATE TABLE IF NOT EXISTS Tracks (
                Id TEXT PRIMARY KEY,
                FilePath TEXT NOT NULL UNIQUE COLLATE NOCASE,
                FileHash TEXT NOT NULL UNIQUE,
                Title TEXT NOT NULL,
                Artist TEXT NOT NULL,
                Album TEXT NOT NULL,
                TrackNumber INTEGER NULL CHECK (TrackNumber IS NULL OR TrackNumber > 0),
                DurationMs INTEGER NOT NULL CHECK (DurationMs >= 0),
                IsOffline INTEGER NOT NULL CHECK (IsOffline IN (0, 1)),
                AddedAt TEXT NOT NULL
            );

            CREATE INDEX IF NOT EXISTS IX_Tracks_Artist_Album
                ON Tracks (Artist, Album, TrackNumber);

            CREATE TABLE IF NOT EXISTS Setlists (
                Id TEXT PRIMARY KEY,
                Name TEXT NOT NULL UNIQUE COLLATE NOCASE,
                CreatedAt TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS SetlistTracks (
                SetlistId TEXT NOT NULL,
                TrackId TEXT NOT NULL,
                Position INTEGER NOT NULL CHECK (Position >= 0),
                PRIMARY KEY (SetlistId, TrackId),
                UNIQUE (SetlistId, Position),
                FOREIGN KEY (SetlistId) REFERENCES Setlists(Id) ON DELETE CASCADE,
                FOREIGN KEY (TrackId) REFERENCES Tracks(Id) ON DELETE CASCADE
            );

            CREATE INDEX IF NOT EXISTS IX_SetlistTracks_Order
                ON SetlistTracks (SetlistId, Position);

            CREATE TABLE IF NOT EXISTS MappingEvents (
                Id TEXT PRIMARY KEY,
                TrackId TEXT NOT NULL,
                TimestampMs INTEGER NOT NULL CHECK (TimestampMs >= 0),
                ActionType INTEGER NOT NULL,
                Bank INTEGER NULL CHECK (Bank IS NULL OR (Bank BETWEEN 1 AND 9)),
                Position INTEGER NULL CHECK (Position IS NULL OR (Position BETWEEN 1 AND 4)),
                FOREIGN KEY (TrackId) REFERENCES Tracks(Id) ON DELETE CASCADE
            );

            CREATE INDEX IF NOT EXISTS IX_MappingEvents_Track_Time
                ON MappingEvents (TrackId, TimestampMs);
            """)
    ];

    public DatabaseInitializer(SqliteConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory ?? throw new ArgumentNullException(nameof(connectionFactory));
    }

    /// <summary>
    /// Executa todas as migrações pendentes no banco de dados.
    /// </summary>
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        var currentVersion = await ReadSchemaVersionAsync(connection, cancellationToken).ConfigureAwait(false);

        foreach (var (version, sql) in Migrations)
        {
            if (version <= currentVersion)
                continue;

            await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                await using (var cmd = connection.CreateCommand())
                {
                    cmd.Transaction = transaction;
                    cmd.CommandText = sql;
                    await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                }

                await using (var versionCmd = connection.CreateCommand())
                {
                    versionCmd.Transaction = transaction;
                    versionCmd.CommandText = $"PRAGMA user_version = {version};";
                    await versionCmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                }

                await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
                throw;
            }
        }
    }

    /// <summary>
    /// Retorna a versão atual do esquema registrada em PRAGMA user_version.
    /// </summary>
    public async Task<int> GetSchemaVersionAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        return await ReadSchemaVersionAsync(connection, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<int> ReadSchemaVersionAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "PRAGMA user_version;";
        var result = await cmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return Convert.ToInt32(result);
    }
}
