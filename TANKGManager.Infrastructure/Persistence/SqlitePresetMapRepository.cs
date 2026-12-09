using Microsoft.Data.Sqlite;
using TANKGManager.Core.Exceptions;
using TANKGManager.Core.Localization;
using TANKGManager.Core.Models;
using TANKGManager.Core.Repositories;
using TANKGManager.Core.Utils;

namespace TANKGManager.Infrastructure.Persistence;

/// <summary>
/// Implementação SQLite dos mapas de presets (tabela PresetMaps; eventos em MappingEvents.MapId).
/// </summary>
public sealed class SqlitePresetMapRepository : IPresetMapRepository
{
    private const int SqliteConstraintErrorCode = 19;
    private readonly SqliteConnectionFactory _connectionFactory;

    public SqlitePresetMapRepository(SqliteConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory ?? throw new ArgumentNullException(nameof(connectionFactory));
    }

    public async Task<IReadOnlyList<PresetMap>> EnsureMapsAsync(Guid trackId)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync().ConfigureAwait(false);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync().ConfigureAwait(false);
        try
        {
            await EnsureActiveMapIdAsync(connection, transaction, trackId).ConfigureAwait(false);
            var maps = await ReadMapsAsync(connection, transaction, trackId).ConfigureAwait(false);
            await transaction.CommitAsync().ConfigureAwait(false);
            return maps;
        }
        catch
        {
            await transaction.RollbackAsync().ConfigureAwait(false);
            throw;
        }
    }

    public async Task<PresetMap> CreateAsync(Guid trackId, string name, Guid? copyFromMapId = null)
    {
        var cleaned = RequireName(name);

        await using var connection = await _connectionFactory.CreateOpenConnectionAsync().ConfigureAwait(false);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync().ConfigureAwait(false);
        try
        {
            // Garante o mapa padrão antes: uma música sem mapa nunca fica só com o novo inativo.
            await EnsureActiveMapIdAsync(connection, transaction, trackId).ConfigureAwait(false);

            var nextOrder = await NextSortOrderAsync(connection, transaction, trackId).ConfigureAwait(false);
            var source = copyFromMapId is { } fromId
                ? await ReadMapAsync(connection, transaction, fromId).ConfigureAwait(false)
                : null;

            var map = new PresetMap(Guid.NewGuid(), trackId, cleaned, nextOrder, isActive: false, followsBacking: source?.FollowsBacking == true);
            await InsertMapAsync(connection, transaction, map).ConfigureAwait(false);

            if (copyFromMapId is { } sourceId)
            {
                // Copia os eventos com Ids novos (o mesmo evento não pode estar em dois mapas).
                await using var copyCmd = connection.CreateCommand();
                copyCmd.Transaction = transaction;
                copyCmd.CommandText = """
                    INSERT INTO MappingEvents (Id, TrackId, TimestampMs, ActionType, Bank, Position, MapId)
                    SELECT lower(substr(h, 1, 8) || '-' || substr(h, 9, 4) || '-' || substr(h, 13, 4) || '-' || substr(h, 17, 4) || '-' || substr(h, 21, 12)),
                           TrackId, TimestampMs, ActionType, Bank, Position, $newMap
                    FROM (SELECT hex(randomblob(16)) AS h, * FROM MappingEvents WHERE MapId = $source AND TrackId = $trackId);
                    """;
                copyCmd.Parameters.AddWithValue("$newMap", map.Id.ToString());
                copyCmd.Parameters.AddWithValue("$source", sourceId.ToString());
                copyCmd.Parameters.AddWithValue("$trackId", trackId.ToString());
                await copyCmd.ExecuteNonQueryAsync().ConfigureAwait(false);
            }

            await transaction.CommitAsync().ConfigureAwait(false);
            return map;
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == SqliteConstraintErrorCode)
        {
            await transaction.RollbackAsync().ConfigureAwait(false);
            throw new DuplicateEntityException(Loc.T("Err_PresetMapDuplicate", cleaned), ex);
        }
        catch
        {
            await transaction.RollbackAsync().ConfigureAwait(false);
            throw;
        }
    }

    public async Task<PresetMap> CreateBackingCopyAsync(Guid trackId, string name, Guid sourceMapId, long backingOffsetMs)
    {
        var cleaned = RequireName(name);

        await using var connection = await _connectionFactory.CreateOpenConnectionAsync().ConfigureAwait(false);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync().ConfigureAwait(false);
        try
        {
            await EnsureActiveMapIdAsync(connection, transaction, trackId).ConfigureAwait(false);
            var source = await ReadMapAsync(connection, transaction, sourceMapId).ConfigureAwait(false);
            if (source is null || source.TrackId != trackId)
                throw new EntityNotFoundException($"Mapa '{sourceMapId}' não encontrado.");

            // Copiar um mapa que já segue a backing não desloca de novo.
            var offset = source.FollowsBacking ? 0 : backingOffsetMs;
            var nextOrder = await NextSortOrderAsync(connection, transaction, trackId).ConfigureAwait(false);
            var map = new PresetMap(Guid.NewGuid(), trackId, cleaned, nextOrder, isActive: false, followsBacking: true);
            await InsertMapAsync(connection, transaction, map).ConfigureAwait(false);

            var sourceEvents = new List<MappingEvent>();
            await using (var readCmd = connection.CreateCommand())
            {
                readCmd.Transaction = transaction;
                readCmd.CommandText = """
                    SELECT Id, TrackId, TimestampMs, ActionType, Bank, Position
                    FROM MappingEvents WHERE MapId = $source ORDER BY TimestampMs;
                    """;
                readCmd.Parameters.AddWithValue("$source", sourceMapId.ToString());
                await using var reader = await readCmd.ExecuteReaderAsync().ConfigureAwait(false);
                while (await reader.ReadAsync().ConfigureAwait(false))
                {
                    sourceEvents.Add(new MappingEvent(
                        Guid.Parse(reader.GetString(0)),
                        Guid.Parse(reader.GetString(1)),
                        reader.GetInt64(2),
                        (MidiActionType)reader.GetInt32(3),
                        reader.IsDBNull(4) ? null : reader.GetInt32(4),
                        reader.IsDBNull(5) ? null : reader.GetInt32(5)));
                }
            }

            foreach (var ev in PresetMapMath.ShiftToBackingTime(sourceEvents, offset, map.Id))
            {
                await using var insert = connection.CreateCommand();
                insert.Transaction = transaction;
                insert.CommandText = """
                    INSERT INTO MappingEvents (Id, TrackId, TimestampMs, ActionType, Bank, Position, MapId)
                    VALUES ($id, $trackId, $ms, $action, $bank, $position, $mapId);
                    """;
                insert.Parameters.AddWithValue("$id", ev.Id.ToString());
                insert.Parameters.AddWithValue("$trackId", ev.TrackId.ToString());
                insert.Parameters.AddWithValue("$ms", ev.TimestampMs);
                insert.Parameters.AddWithValue("$action", (int)ev.ActionType);
                insert.Parameters.AddWithValue("$bank", (object?)ev.Bank ?? DBNull.Value);
                insert.Parameters.AddWithValue("$position", (object?)ev.Position ?? DBNull.Value);
                insert.Parameters.AddWithValue("$mapId", map.Id.ToString());
                await insert.ExecuteNonQueryAsync().ConfigureAwait(false);
            }

            await SetActiveForBackingInternalAsync(connection, transaction, trackId, map.Id).ConfigureAwait(false);
            await transaction.CommitAsync().ConfigureAwait(false);
            return new PresetMap(map.Id, trackId, map.Name, map.SortOrder, isActive: false, followsBacking: true, isActiveForBacking: true);
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == SqliteConstraintErrorCode)
        {
            await transaction.RollbackAsync().ConfigureAwait(false);
            throw new DuplicateEntityException(Loc.T("Err_PresetMapDuplicate", cleaned), ex);
        }
        catch
        {
            await transaction.RollbackAsync().ConfigureAwait(false);
            throw;
        }
    }

    public async Task RenameAsync(Guid mapId, string name)
    {
        var cleaned = RequireName(name);

        await using var connection = await _connectionFactory.CreateOpenConnectionAsync().ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "UPDATE PresetMaps SET Name = $name WHERE Id = $id;";
        cmd.Parameters.AddWithValue("$name", cleaned);
        cmd.Parameters.AddWithValue("$id", mapId.ToString());
        try
        {
            if (await cmd.ExecuteNonQueryAsync().ConfigureAwait(false) == 0)
                throw new EntityNotFoundException($"Mapa '{mapId}' não encontrado.");
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == SqliteConstraintErrorCode)
        {
            throw new DuplicateEntityException(Loc.T("Err_PresetMapDuplicate", cleaned), ex);
        }
    }

    public async Task DeleteAsync(Guid mapId)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync().ConfigureAwait(false);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync().ConfigureAwait(false);
        try
        {
            var map = await ReadMapAsync(connection, transaction, mapId).ConfigureAwait(false)
                ?? throw new EntityNotFoundException($"Mapa '{mapId}' não encontrado.");

            var siblings = await ReadMapsAsync(connection, transaction, map.TrackId).ConfigureAwait(false);
            if (!map.FollowsBacking && siblings.Count(m => !m.FollowsBacking) <= 1)
                throw new InvalidOperationException(Loc.T("Err_PresetMapLast"));

            // Os eventos saem junto (ON DELETE CASCADE); apaga explicitamente por segurança.
            await using (var cmd = connection.CreateCommand())
            {
                cmd.Transaction = transaction;
                cmd.CommandText = """
                    DELETE FROM MappingEvents WHERE MapId = $id;
                    DELETE FROM PresetMaps WHERE Id = $id;
                    """;
                cmd.Parameters.AddWithValue("$id", mapId.ToString());
                await cmd.ExecuteNonQueryAsync().ConfigureAwait(false);
            }

            if (map.IsActive)
            {
                var next = siblings.First(m => m.Id != mapId && !m.FollowsBacking);
                await SetActiveInternalAsync(connection, transaction, next.TrackId, next.Id).ConfigureAwait(false);
            }

            await transaction.CommitAsync().ConfigureAwait(false);
        }
        catch
        {
            await transaction.RollbackAsync().ConfigureAwait(false);
            throw;
        }
    }

    public async Task SetActiveAsync(Guid mapId, AudioSourceMode source = AudioSourceMode.Original)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync().ConfigureAwait(false);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync().ConfigureAwait(false);
        try
        {
            var map = await ReadMapAsync(connection, transaction, mapId).ConfigureAwait(false)
                ?? throw new EntityNotFoundException($"Mapa '{mapId}' não encontrado.");
            if (source == AudioSourceMode.Backing)
                await SetActiveForBackingInternalAsync(connection, transaction, map.TrackId, mapId).ConfigureAwait(false);
            else if (map.FollowsBacking)
                throw new InvalidOperationException(Loc.T("Err_PresetMapBackingOnOriginal"));
            else
                await SetActiveInternalAsync(connection, transaction, map.TrackId, mapId).ConfigureAwait(false);
            await transaction.CommitAsync().ConfigureAwait(false);
        }
        catch
        {
            await transaction.RollbackAsync().ConfigureAwait(false);
            throw;
        }
    }

    public async Task<IReadOnlyList<string>> GetAllNamesAsync()
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync().ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT DISTINCT Name FROM PresetMaps ORDER BY Name COLLATE NOCASE;";
        var names = new List<string>();
        await using var reader = await cmd.ExecuteReaderAsync().ConfigureAwait(false);
        while (await reader.ReadAsync().ConfigureAwait(false))
            names.Add(reader.GetString(0));
        return names
            .GroupBy(n => n, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .ToList();
    }

    /// <summary>
    /// Id do mapa ativo da música, criando o mapa padrão se ela não tiver nenhum e ativando o
    /// primeiro se nenhum estiver ativo. Usado também pelo <see cref="SqliteMappingRepository"/>.
    /// </summary>
    internal static async Task<Guid> EnsureActiveMapIdAsync(SqliteConnection connection, SqliteTransaction transaction, Guid trackId)
    {
        var maps = (await ReadMapsAsync(connection, transaction, trackId).ConfigureAwait(false))
            .Where(m => !m.FollowsBacking)
            .ToList();
        if (maps.FirstOrDefault(m => m.IsActive) is { } active)
            return active.Id;

        if (maps.Count > 0)
        {
            await SetActiveInternalAsync(connection, transaction, trackId, maps[0].Id).ConfigureAwait(false);
            return maps[0].Id;
        }

        var order = await NextSortOrderAsync(connection, transaction, trackId).ConfigureAwait(false);
        var created = new PresetMap(Guid.NewGuid(), trackId, DatabaseInitializer.DefaultMapName, order, isActive: true);
        await InsertMapAsync(connection, transaction, created).ConfigureAwait(false);

        // Eventos antigos sem mapa (não deveria haver depois da migração) passam para o padrão.
        await using var adopt = connection.CreateCommand();
        adopt.Transaction = transaction;
        adopt.CommandText = "UPDATE MappingEvents SET MapId = $map WHERE TrackId = $trackId AND MapId IS NULL;";
        adopt.Parameters.AddWithValue("$map", created.Id.ToString());
        adopt.Parameters.AddWithValue("$trackId", trackId.ToString());
        await adopt.ExecuteNonQueryAsync().ConfigureAwait(false);

        return created.Id;
    }

    private static string RequireName(string? name)
    {
        try
        {
            return PresetMap.NormalizeName(name) ?? throw new ArgumentException(Loc.T("Err_PresetMapNameEmpty"));
        }
        catch (ArgumentException ex) when (ex.ParamName == "name")
        {
            throw new ArgumentException(Loc.T("Err_PresetMapNameTooLong", PresetMap.MaxNameLength), ex);
        }
    }

    private static async Task<int> NextSortOrderAsync(SqliteConnection connection, SqliteTransaction transaction, Guid trackId)
    {
        await using var cmd = connection.CreateCommand();
        cmd.Transaction = transaction;
        cmd.CommandText = "SELECT COALESCE(MAX(SortOrder), -1) + 1 FROM PresetMaps WHERE TrackId = $trackId;";
        cmd.Parameters.AddWithValue("$trackId", trackId.ToString());
        return Convert.ToInt32(await cmd.ExecuteScalarAsync().ConfigureAwait(false));
    }

    private static async Task SetActiveForBackingInternalAsync(SqliteConnection connection, SqliteTransaction transaction, Guid trackId, Guid mapId)
    {
        await using var cmd = connection.CreateCommand();
        cmd.Transaction = transaction;
        cmd.CommandText = """
            UPDATE PresetMaps SET IsActiveForBacking = 0 WHERE TrackId = $trackId AND IsActiveForBacking = 1;
            UPDATE PresetMaps SET IsActiveForBacking = 1 WHERE Id = $id;
            """;
        cmd.Parameters.AddWithValue("$trackId", trackId.ToString());
        cmd.Parameters.AddWithValue("$id", mapId.ToString());
        await cmd.ExecuteNonQueryAsync().ConfigureAwait(false);
    }

    private static async Task SetActiveInternalAsync(SqliteConnection connection, SqliteTransaction transaction, Guid trackId, Guid mapId)
    {
        await using var cmd = connection.CreateCommand();
        cmd.Transaction = transaction;
        // Desliga todos antes de ligar o escolhido (o índice único só permite um ativo).
        cmd.CommandText = """
            UPDATE PresetMaps SET IsActive = 0 WHERE TrackId = $trackId AND IsActive = 1;
            UPDATE PresetMaps SET IsActive = 1 WHERE Id = $id;
            """;
        cmd.Parameters.AddWithValue("$trackId", trackId.ToString());
        cmd.Parameters.AddWithValue("$id", mapId.ToString());
        await cmd.ExecuteNonQueryAsync().ConfigureAwait(false);
    }

    private static async Task InsertMapAsync(SqliteConnection connection, SqliteTransaction transaction, PresetMap map)
    {
        await using var cmd = connection.CreateCommand();
        cmd.Transaction = transaction;
        cmd.CommandText = """
            INSERT INTO PresetMaps (Id, TrackId, Name, SortOrder, IsActive, FollowsBacking, IsActiveForBacking)
            VALUES ($id, $trackId, $name, $order, $active, $followsBacking, 0);
            """;
        cmd.Parameters.AddWithValue("$id", map.Id.ToString());
        cmd.Parameters.AddWithValue("$trackId", map.TrackId.ToString());
        cmd.Parameters.AddWithValue("$name", map.Name);
        cmd.Parameters.AddWithValue("$order", map.SortOrder);
        cmd.Parameters.AddWithValue("$active", map.IsActive ? 1 : 0);
        cmd.Parameters.AddWithValue("$followsBacking", map.FollowsBacking ? 1 : 0);
        await cmd.ExecuteNonQueryAsync().ConfigureAwait(false);
    }

    private static async Task<PresetMap?> ReadMapAsync(SqliteConnection connection, SqliteTransaction transaction, Guid mapId)
    {
        await using var cmd = connection.CreateCommand();
        cmd.Transaction = transaction;
        cmd.CommandText = "SELECT Id, TrackId, Name, SortOrder, IsActive, FollowsBacking, IsActiveForBacking FROM PresetMaps WHERE Id = $id;";
        cmd.Parameters.AddWithValue("$id", mapId.ToString());
        await using var reader = await cmd.ExecuteReaderAsync().ConfigureAwait(false);
        return await reader.ReadAsync().ConfigureAwait(false) ? MapRow(reader) : null;
    }

    private static async Task<IReadOnlyList<PresetMap>> ReadMapsAsync(SqliteConnection connection, SqliteTransaction transaction, Guid trackId)
    {
        await using var cmd = connection.CreateCommand();
        cmd.Transaction = transaction;
        cmd.CommandText = """
            SELECT Id, TrackId, Name, SortOrder, IsActive, FollowsBacking, IsActiveForBacking FROM PresetMaps
            WHERE TrackId = $trackId
            ORDER BY SortOrder, Name COLLATE NOCASE;
            """;
        cmd.Parameters.AddWithValue("$trackId", trackId.ToString());
        var maps = new List<PresetMap>();
        await using var reader = await cmd.ExecuteReaderAsync().ConfigureAwait(false);
        while (await reader.ReadAsync().ConfigureAwait(false))
            maps.Add(MapRow(reader));
        return maps;
    }

    private static PresetMap MapRow(SqliteDataReader reader) => new(
        Guid.Parse(reader.GetString(0)),
        Guid.Parse(reader.GetString(1)),
        reader.GetString(2),
        reader.GetInt32(3),
        reader.GetInt32(4) == 1,
        reader.GetInt32(5) == 1,
        reader.GetInt32(6) == 1);
}
