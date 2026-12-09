using Microsoft.Data.Sqlite;
using TANKGManager.Core.Exceptions;
using TANKGManager.Core.Models;
using TANKGManager.Core.Repositories;

namespace TANKGManager.Infrastructure.Persistence;

/// <summary>
/// Implementação SQLite para persistência de eventos de mapeamento.
/// </summary>
public sealed class SqliteMappingRepository : IMappingRepository
{
    private const int SqliteConstraintErrorCode = 19;
    private readonly SqliteConnectionFactory _connectionFactory;

    public SqliteMappingRepository(SqliteConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory ?? throw new ArgumentNullException(nameof(connectionFactory));
    }

    public async Task<IReadOnlyList<MappingEvent>> GetByTrackIdAsync(Guid trackId)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync().ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT e.Id, e.TrackId, e.TimestampMs, e.ActionType, e.Bank, e.Position, e.MapId
            FROM MappingEvents e
            JOIN PresetMaps p ON p.Id = e.MapId
            WHERE e.TrackId = $trackId AND p.IsActive = 1
            ORDER BY e.TimestampMs ASC;
            """;
        cmd.Parameters.AddWithValue("$trackId", trackId.ToString());
        return await ReadEventsAsync(cmd).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<MappingEvent>> GetByMapIdAsync(Guid mapId)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync().ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT Id, TrackId, TimestampMs, ActionType, Bank, Position, MapId
            FROM MappingEvents
            WHERE MapId = $mapId
            ORDER BY TimestampMs ASC;
            """;
        cmd.Parameters.AddWithValue("$mapId", mapId.ToString());
        return await ReadEventsAsync(cmd).ConfigureAwait(false);
    }

    private static async Task<IReadOnlyList<MappingEvent>> ReadEventsAsync(SqliteCommand cmd)
    {
        var mappings = new List<MappingEvent>();
        await using var reader = await cmd.ExecuteReaderAsync().ConfigureAwait(false);
        while (await reader.ReadAsync().ConfigureAwait(false))
        {
            mappings.Add(MapMappingEvent(reader));
        }

        return mappings;
    }

    public async Task<MappingEvent> AddAsync(MappingEvent mappingEvent)
    {
        ArgumentNullException.ThrowIfNull(mappingEvent);

        await using var connection = await _connectionFactory.CreateOpenConnectionAsync().ConfigureAwait(false);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync().ConfigureAwait(false);
        try
        {
            // Sem mapa definido: entra no mapa ativo da música.
            if (mappingEvent.MapId is null)
            {
                var activeMapId = await SqlitePresetMapRepository
                    .EnsureActiveMapIdAsync(connection, transaction, mappingEvent.TrackId).ConfigureAwait(false);
                mappingEvent = mappingEvent.WithMapId(activeMapId);
            }

            await using (var cmd = connection.CreateCommand())
            {
                cmd.Transaction = transaction;
                cmd.CommandText = InsertSql;
                BindMappingParameters(cmd, mappingEvent);
                await cmd.ExecuteNonQueryAsync().ConfigureAwait(false);
            }

            await transaction.CommitAsync().ConfigureAwait(false);
            return mappingEvent;
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == SqliteConstraintErrorCode)
        {
            await transaction.RollbackAsync().ConfigureAwait(false);
            throw new DuplicateEntityException($"Já existe um evento com o Id '{mappingEvent.Id}'.", ex);
        }
        catch
        {
            await transaction.RollbackAsync().ConfigureAwait(false);
            throw;
        }
    }

    public async Task UpdateAsync(MappingEvent mappingEvent)
    {
        ArgumentNullException.ThrowIfNull(mappingEvent);

        await using var connection = await _connectionFactory.CreateOpenConnectionAsync().ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            UPDATE MappingEvents
            SET TrackId = $trackId,
                TimestampMs = $timestampMs,
                ActionType = $actionType,
                Bank = $bank,
                Position = $position
            WHERE Id = $id;
            """;
        BindMappingParameters(cmd, mappingEvent);

        var affected = await cmd.ExecuteNonQueryAsync().ConfigureAwait(false);
        if (affected == 0)
            throw new EntityNotFoundException($"Evento '{mappingEvent.Id}' não encontrado para atualização.");
    }

    public async Task DeleteAsync(Guid id)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync().ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "DELETE FROM MappingEvents WHERE Id = $id;";
        cmd.Parameters.AddWithValue("$id", id.ToString());
        await cmd.ExecuteNonQueryAsync().ConfigureAwait(false);
    }

    public async Task ReplaceTrackMappingsAsync(Guid trackId, IEnumerable<MappingEvent> newMappings)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync().ConfigureAwait(false);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync().ConfigureAwait(false);

        try
        {
            var activeMapId = await SqlitePresetMapRepository
                .EnsureActiveMapIdAsync(connection, transaction, trackId).ConfigureAwait(false);

            await using (var deleteCmd = connection.CreateCommand())
            {
                deleteCmd.Transaction = transaction;
                deleteCmd.CommandText = "DELETE FROM MappingEvents WHERE MapId = $mapId;";
                deleteCmd.Parameters.AddWithValue("$mapId", activeMapId.ToString());
                await deleteCmd.ExecuteNonQueryAsync().ConfigureAwait(false);
            }

            foreach (var mapping in newMappings)
            {
                await using (var insertCmd = connection.CreateCommand())
                {
                    insertCmd.Transaction = transaction;
                    insertCmd.CommandText = InsertSql;
                    BindMappingParameters(insertCmd, mapping.WithMapId(activeMapId));
                    await insertCmd.ExecuteNonQueryAsync().ConfigureAwait(false);
                }
            }

            await transaction.CommitAsync().ConfigureAwait(false);
        }
        catch
        {
            await transaction.RollbackAsync().ConfigureAwait(false);
            throw;
        }
    }

    private const string InsertSql = """
        INSERT INTO MappingEvents (Id, TrackId, TimestampMs, ActionType, Bank, Position, MapId)
        VALUES ($id, $trackId, $timestampMs, $actionType, $bank, $position, $mapId);
        """;

    private static void BindMappingParameters(SqliteCommand cmd, MappingEvent mapping)
    {
        cmd.Parameters.AddWithValue("$id", mapping.Id.ToString());
        cmd.Parameters.AddWithValue("$trackId", mapping.TrackId.ToString());
        cmd.Parameters.AddWithValue("$timestampMs", mapping.TimestampMs);
        cmd.Parameters.AddWithValue("$actionType", (int)mapping.ActionType);
        cmd.Parameters.AddWithValue("$bank", (object?)mapping.Bank ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$position", (object?)mapping.Position ?? DBNull.Value);
        if (cmd.CommandText.Contains("$mapId", StringComparison.Ordinal))
            cmd.Parameters.AddWithValue("$mapId", mapping.MapId?.ToString() ?? (object)DBNull.Value);
    }

    private static MappingEvent MapMappingEvent(SqliteDataReader reader)
    {
        return new MappingEvent(
            id: Guid.Parse(reader.GetString(0)),
            trackId: Guid.Parse(reader.GetString(1)),
            timestampMs: reader.GetInt64(2),
            actionType: (MidiActionType)reader.GetInt32(3),
            bank: reader.IsDBNull(4) ? null : reader.GetInt32(4),
            position: reader.IsDBNull(5) ? null : reader.GetInt32(5),
            mapId: reader.IsDBNull(6) ? null : Guid.Parse(reader.GetString(6)));
    }
}
