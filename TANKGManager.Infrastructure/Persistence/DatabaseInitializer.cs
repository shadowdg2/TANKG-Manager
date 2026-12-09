using TANKGManager.Core.Localization;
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
            """),

        // v2 (pós-1.0): backing tracks vinculadas às músicas. Só cria tabela nova, então os
        // dados existentes ficam intactos. Sem UNIQUE em TrackId: o banco já aceita várias
        // backings por música. Apagar a música apaga só o vínculo (cascata), nunca o arquivo.
        (2, """
            CREATE TABLE IF NOT EXISTS BackingTracks (
                Id TEXT PRIMARY KEY,
                TrackId TEXT NOT NULL,
                FilePath TEXT NOT NULL COLLATE NOCASE,
                OffsetMs INTEGER NOT NULL DEFAULT 0,
                Volume REAL NOT NULL DEFAULT 1.0 CHECK (Volume BETWEEN 0.0 AND 1.0),
                PreferredMode INTEGER NOT NULL DEFAULT 1 CHECK (PreferredMode IN (0, 1)),
                IsOffline INTEGER NOT NULL DEFAULT 0 CHECK (IsOffline IN (0, 1)),
                AddedAt TEXT NOT NULL,
                UNIQUE (TrackId, FilePath),
                FOREIGN KEY (TrackId) REFERENCES Tracks(Id) ON DELETE CASCADE
            );
            """),

        // v3: distingue "o usuário escolheu Original/Backing nesta música" de "segue a preferência
        // geral". Vínculos já salvos em Original só podem ter vindo de uma escolha do usuário
        // (o padrão era Backing), então ficam marcados como escolhidos e não mudam.
        (3, """
            ALTER TABLE BackingTracks
                ADD COLUMN ModeChosenByUser INTEGER NOT NULL DEFAULT 0 CHECK (ModeChosenByUser IN (0, 1));

            UPDATE BackingTracks SET ModeChosenByUser = CASE WHEN PreferredMode = 0 THEN 1 ELSE 0 END;
            """),

        // v4: (a) volume da backing até 150% (o SQLite não altera um CHECK: a tabela é recriada
        // com os mesmos dados); (b) cada setlist pode escolher se as backings começam em Original
        // ou Backing (nulo = segue as Configurações).
        (4, """
            CREATE TABLE BackingTracks_v4 (
                Id TEXT PRIMARY KEY,
                TrackId TEXT NOT NULL,
                FilePath TEXT NOT NULL COLLATE NOCASE,
                OffsetMs INTEGER NOT NULL DEFAULT 0,
                Volume REAL NOT NULL DEFAULT 1.0 CHECK (Volume BETWEEN 0.0 AND 1.5),
                PreferredMode INTEGER NOT NULL DEFAULT 1 CHECK (PreferredMode IN (0, 1)),
                IsOffline INTEGER NOT NULL DEFAULT 0 CHECK (IsOffline IN (0, 1)),
                AddedAt TEXT NOT NULL,
                ModeChosenByUser INTEGER NOT NULL DEFAULT 0 CHECK (ModeChosenByUser IN (0, 1)),
                UNIQUE (TrackId, FilePath),
                FOREIGN KEY (TrackId) REFERENCES Tracks(Id) ON DELETE CASCADE
            );

            INSERT INTO BackingTracks_v4 (Id, TrackId, FilePath, OffsetMs, Volume, PreferredMode, IsOffline, AddedAt, ModeChosenByUser)
                SELECT Id, TrackId, FilePath, OffsetMs, Volume, PreferredMode, IsOffline, AddedAt, ModeChosenByUser FROM BackingTracks;

            DROP TABLE BackingTracks;
            ALTER TABLE BackingTracks_v4 RENAME TO BackingTracks;

            ALTER TABLE Setlists
                ADD COLUMN BackingStartMode INTEGER NULL CHECK (BackingStartMode IS NULL OR BackingStartMode IN (0, 1));
            """),

        // v5: afinação da guitarra por música (texto livre, opcional; ex.: "Drop D").
        (5, """
            ALTER TABLE Tracks
                ADD COLUMN Tuning TEXT NULL CHECK (Tuning IS NULL OR length(Tuning) BETWEEN 1 AND 40);

            CREATE INDEX IF NOT EXISTS IX_Tracks_Tuning ON Tracks (Tuning COLLATE NOCASE);
            """),

        // v6: vários mapas de presets por música ("Base", "Solo"...). Os presets que já existem
        // viram o mapa padrão (ativo) de cada música, sem perder nada. A setlist pode pedir um
        // mapa pelo nome (nulo = cada música usa o seu ativo). $defaultMapName = nome traduzido.
        (6, """
            CREATE TABLE IF NOT EXISTS PresetMaps (
                Id TEXT PRIMARY KEY,
                TrackId TEXT NOT NULL,
                Name TEXT NOT NULL COLLATE NOCASE CHECK (length(Name) BETWEEN 1 AND 40),
                SortOrder INTEGER NOT NULL DEFAULT 0,
                IsActive INTEGER NOT NULL DEFAULT 0 CHECK (IsActive IN (0, 1)),
                UNIQUE (TrackId, Name),
                FOREIGN KEY (TrackId) REFERENCES Tracks(Id) ON DELETE CASCADE
            );

            CREATE UNIQUE INDEX IF NOT EXISTS UX_PresetMaps_Active ON PresetMaps (TrackId) WHERE IsActive = 1;

            INSERT INTO PresetMaps (Id, TrackId, Name, SortOrder, IsActive)
                SELECT lower(substr(h, 1, 8) || '-' || substr(h, 9, 4) || '-' || substr(h, 13, 4) || '-' || substr(h, 17, 4) || '-' || substr(h, 21, 12)),
                       TrackId, $defaultMapName, 0, 1
                FROM (SELECT TrackId, hex(randomblob(16)) AS h FROM (SELECT DISTINCT TrackId FROM MappingEvents));

            ALTER TABLE MappingEvents
                ADD COLUMN MapId TEXT NULL REFERENCES PresetMaps(Id) ON DELETE CASCADE;

            UPDATE MappingEvents
                SET MapId = (SELECT p.Id FROM PresetMaps p WHERE p.TrackId = MappingEvents.TrackId);

            CREATE INDEX IF NOT EXISTS IX_MappingEvents_Map_Time ON MappingEvents (MapId, TimestampMs);

            ALTER TABLE Setlists
                ADD COLUMN PresetMapName TEXT NULL CHECK (PresetMapName IS NULL OR length(PresetMapName) BETWEEN 1 AND 40);
            """),

        // v7: mapa de presets que segue o tempo da BACKING (opção A da 7D). FollowsBacking = tempos
        // no arquivo da backing; IsActiveForBacking = mapa escolhido para tocar com a chave em
        // Backing (um por música; sem escolha, vale o ativo). Mapas existentes não mudam.
        (7, """
            ALTER TABLE PresetMaps
                ADD COLUMN FollowsBacking INTEGER NOT NULL DEFAULT 0 CHECK (FollowsBacking IN (0, 1));
            ALTER TABLE PresetMaps
                ADD COLUMN IsActiveForBacking INTEGER NOT NULL DEFAULT 0 CHECK (IsActiveForBacking IN (0, 1));

            CREATE UNIQUE INDEX IF NOT EXISTS UX_PresetMaps_ActiveForBacking
                ON PresetMaps (TrackId) WHERE IsActiveForBacking = 1;
            """),

        // v8: BPM da música e contagem de um compasso antes do play (8B). Bpm nulo = sem BPM
        // (sem contagem); CountInMode 0 = segue as Configurações, 1 = sempre, 2 = nunca.
        (8, """
            ALTER TABLE Tracks
                ADD COLUMN Bpm REAL NULL CHECK (Bpm IS NULL OR Bpm BETWEEN 30 AND 300);
            ALTER TABLE Tracks
                ADD COLUMN CountInMode INTEGER NOT NULL DEFAULT 0 CHECK (CountInMode IN (0, 1, 2));
            """)
    ];

    /// <summary>Nome do mapa de presets criado automaticamente (traduzido no idioma do app).</summary>
    public static string DefaultMapName => Loc.T("PresetMap_DefaultName");

    /// <summary>Versão do esquema depois de todas as migrações.</summary>
    public static int LatestSchemaVersion => Migrations[^1].Version;

    public DatabaseInitializer(SqliteConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory ?? throw new ArgumentNullException(nameof(connectionFactory));
    }

    /// <summary>
    /// Executa todas as migrações pendentes no banco de dados.
    /// </summary>
    public Task InitializeAsync(CancellationToken cancellationToken = default) =>
        MigrateToAsync(LatestSchemaVersion, cancellationToken);

    /// <summary>
    /// Executa as migrações pendentes até <paramref name="targetVersion"/> (inclusive).
    /// Usado pelos testes para simular um banco antigo antes de atualizar.
    /// </summary>
    public async Task MigrateToAsync(int targetVersion, CancellationToken cancellationToken = default)
    {
        if (targetVersion < 0 || targetVersion > LatestSchemaVersion)
            throw new ArgumentOutOfRangeException(nameof(targetVersion));

        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        var currentVersion = await ReadSchemaVersionAsync(connection, cancellationToken).ConfigureAwait(false);

        foreach (var (version, sql) in Migrations)
        {
            if (version <= currentVersion || version > targetVersion)
                continue;

            await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                await using (var cmd = connection.CreateCommand())
                {
                    cmd.Transaction = transaction;
                    cmd.CommandText = sql;
                    if (sql.Contains("$defaultMapName", StringComparison.Ordinal))
                        cmd.Parameters.AddWithValue("$defaultMapName", DefaultMapName);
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
