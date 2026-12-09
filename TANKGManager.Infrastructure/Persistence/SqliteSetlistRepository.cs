using System.Globalization;
using Microsoft.Data.Sqlite;
using TANKGManager.Core.Exceptions;
using TANKGManager.Core.Models;
using TANKGManager.Core.Repositories;
using TANKGManager.Core.Localization;

namespace TANKGManager.Infrastructure.Persistence;

/// <summary>
/// Implementação SQLite do repositório de Setlists e suas faixas ordenadas.
/// </summary>
public sealed class SqliteSetlistRepository : ISetlistRepository
{
    private const int SqliteConstraintErrorCode = 19;
    private readonly SqliteConnectionFactory _connectionFactory;

    public SqliteSetlistRepository(SqliteConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory ?? throw new ArgumentNullException(nameof(connectionFactory));
    }

    public async Task<Setlist> AddAsync(Setlist setlist, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(setlist);

        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO Setlists (Id, Name, CreatedAt, BackingStartMode, PresetMapName)
            VALUES ($id, $name, $createdAt, $backingStart, $presetMap);
            """;
        cmd.Parameters.AddWithValue("$id", setlist.Id.ToString());
        cmd.Parameters.AddWithValue("$name", setlist.Name);
        cmd.Parameters.AddWithValue("$createdAt", setlist.CreatedAt.ToString("O", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$backingStart", BackingStartToDb(setlist.BackingStartMode));
        cmd.Parameters.AddWithValue("$presetMap", (object?)setlist.PresetMapName ?? DBNull.Value);

        try
        {
            await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            return setlist;
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == SqliteConstraintErrorCode)
        {
            throw new DuplicateEntityException(Loc.T("Err_SetlistDuplicate", setlist.Name), ex);
        }
    }

    public async Task<Setlist?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT Id, Name, CreatedAt, BackingStartMode, PresetMapName FROM Setlists WHERE Id = $id;";
        cmd.Parameters.AddWithValue("$id", id.ToString());

        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        return await reader.ReadAsync(cancellationToken).ConfigureAwait(false)
            ? MapSetlist(reader)
            : null;
    }

    public async Task<IReadOnlyList<Setlist>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT Id, Name, CreatedAt, BackingStartMode, PresetMapName FROM Setlists ORDER BY Name COLLATE NOCASE;";

        var setlists = new List<Setlist>();
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            setlists.Add(MapSetlist(reader));
        }

        return setlists;
    }

    public async Task UpdateAsync(Setlist setlist, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(setlist);

        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            UPDATE Setlists
            SET Name = $name,
                CreatedAt = $createdAt,
                BackingStartMode = $backingStart,
                PresetMapName = $presetMap
            WHERE Id = $id;
            """;
        cmd.Parameters.AddWithValue("$id", setlist.Id.ToString());
        cmd.Parameters.AddWithValue("$name", setlist.Name);
        cmd.Parameters.AddWithValue("$createdAt", setlist.CreatedAt.ToString("O", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$backingStart", BackingStartToDb(setlist.BackingStartMode));
        cmd.Parameters.AddWithValue("$presetMap", (object?)setlist.PresetMapName ?? DBNull.Value);

        try
        {
            var affected = await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            if (affected == 0)
                throw new EntityNotFoundException($"Setlist '{setlist.Id}' não encontrada para atualização.");
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == SqliteConstraintErrorCode)
        {
            throw new DuplicateEntityException(Loc.T("Err_SetlistDuplicate", setlist.Name), ex);
        }
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "DELETE FROM Setlists WHERE Id = $id;";
        cmd.Parameters.AddWithValue("$id", id.ToString());
        await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task AddTrackAsync(Guid setlistId, Guid trackId, int? position = null, CancellationToken cancellationToken = default)
    {
        if (position is < 0)
            throw new ArgumentOutOfRangeException(nameof(position), "A posição não pode ser negativa.");

        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            await EnsureSetlistAndTrackExistAsync(connection, transaction, setlistId, trackId, cancellationToken).ConfigureAwait(false);

            var currentTrackIds = await ReadOrderedTrackIdsAsync(connection, transaction, setlistId, cancellationToken).ConfigureAwait(false);
            if (currentTrackIds.Contains(trackId))
                throw new DuplicateEntityException($"A música '{trackId}' já pertence à setlist '{setlistId}'.");

            var targetIndex = position.HasValue
                ? Math.Min(position.Value, currentTrackIds.Count)
                : currentTrackIds.Count;

            currentTrackIds.Insert(targetIndex, trackId);
            await ReplaceSetlistTracksAsync(connection, transaction, setlistId, currentTrackIds, cancellationToken).ConfigureAwait(false);

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            throw;
        }
    }

    public async Task RemoveTrackAsync(Guid setlistId, Guid trackId, CancellationToken cancellationToken = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            var currentTrackIds = await ReadOrderedTrackIdsAsync(connection, transaction, setlistId, cancellationToken).ConfigureAwait(false);
            if (currentTrackIds.Remove(trackId))
            {
                await ReplaceSetlistTracksAsync(connection, transaction, setlistId, currentTrackIds, cancellationToken).ConfigureAwait(false);
            }

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            throw;
        }
    }

    public async Task<IReadOnlyList<SetlistTrack>> GetTracksAsync(Guid setlistId, CancellationToken cancellationToken = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT SetlistId, TrackId, Position
            FROM SetlistTracks
            WHERE SetlistId = $setlistId
            ORDER BY Position ASC;
            """;
        cmd.Parameters.AddWithValue("$setlistId", setlistId.ToString());

        var result = new List<SetlistTrack>();
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            result.Add(new SetlistTrack(
                Guid.Parse(reader.GetString(0)),
                Guid.Parse(reader.GetString(1)),
                reader.GetInt32(2)));
        }

        return result;
    }

    public async Task ReorderTracksAsync(Guid setlistId, IReadOnlyList<Guid> orderedTrackIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(orderedTrackIds);

        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            var existing = await ReadOrderedTrackIdsAsync(connection, transaction, setlistId, cancellationToken).ConfigureAwait(false);
            if (orderedTrackIds.Count != existing.Count ||
                orderedTrackIds.Distinct().Count() != orderedTrackIds.Count ||
                !existing.ToHashSet().SetEquals(orderedTrackIds))
            {
                throw new ArgumentException(
                    "A lista de reordenação deve conter exatamente as mesmas músicas atualmente presentes na setlist, sem duplicatas.",
                    nameof(orderedTrackIds));
            }

            await ReplaceSetlistTracksAsync(connection, transaction, setlistId, orderedTrackIds, cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            throw;
        }
    }

    private static async Task EnsureSetlistAndTrackExistAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        Guid setlistId,
        Guid trackId,
        CancellationToken cancellationToken)
    {
        await using (var setlistCmd = connection.CreateCommand())
        {
            setlistCmd.Transaction = transaction;
            setlistCmd.CommandText = "SELECT 1 FROM Setlists WHERE Id = $id;";
            setlistCmd.Parameters.AddWithValue("$id", setlistId.ToString());
            if (await setlistCmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is null)
                throw new EntityNotFoundException($"Setlist '{setlistId}' não encontrada.");
        }

        await using (var trackCmd = connection.CreateCommand())
        {
            trackCmd.Transaction = transaction;
            trackCmd.CommandText = "SELECT 1 FROM Tracks WHERE Id = $id;";
            trackCmd.Parameters.AddWithValue("$id", trackId.ToString());
            if (await trackCmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is null)
                throw new EntityNotFoundException($"Música '{trackId}' não encontrada.");
        }
    }

    private static async Task<List<Guid>> ReadOrderedTrackIdsAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        Guid setlistId,
        CancellationToken cancellationToken)
    {
        await using var cmd = connection.CreateCommand();
        cmd.Transaction = transaction;
        cmd.CommandText = """
            SELECT TrackId
            FROM SetlistTracks
            WHERE SetlistId = $setlistId
            ORDER BY Position ASC;
            """;
        cmd.Parameters.AddWithValue("$setlistId", setlistId.ToString());

        var ids = new List<Guid>();
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            ids.Add(Guid.Parse(reader.GetString(0)));
        }

        return ids;
    }

    private static async Task ReplaceSetlistTracksAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        Guid setlistId,
        IReadOnlyList<Guid> orderedTrackIds,
        CancellationToken cancellationToken)
    {
        await using (var deleteCmd = connection.CreateCommand())
        {
            deleteCmd.Transaction = transaction;
            deleteCmd.CommandText = "DELETE FROM SetlistTracks WHERE SetlistId = $setlistId;";
            deleteCmd.Parameters.AddWithValue("$setlistId", setlistId.ToString());
            await deleteCmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        for (var i = 0; i < orderedTrackIds.Count; i++)
        {
            await using var insertCmd = connection.CreateCommand();
            insertCmd.Transaction = transaction;
            insertCmd.CommandText = """
                INSERT INTO SetlistTracks (SetlistId, TrackId, Position)
                VALUES ($setlistId, $trackId, $position);
                """;
            insertCmd.Parameters.AddWithValue("$setlistId", setlistId.ToString());
            insertCmd.Parameters.AddWithValue("$trackId", orderedTrackIds[i].ToString());
            insertCmd.Parameters.AddWithValue("$position", i);
            await insertCmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private static Setlist MapSetlist(SqliteDataReader reader)
    {
        return new Setlist(
            id: Guid.Parse(reader.GetString(0)),
            name: reader.GetString(1),
            createdAt: DateTimeOffset.Parse(reader.GetString(2), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
            backingStartMode: reader.IsDBNull(3) ? null : (AudioSourceMode)reader.GetInt32(3),
            presetMapName: reader.IsDBNull(4) ? null : reader.GetString(4));
    }

    private static object BackingStartToDb(AudioSourceMode? mode) => mode is { } m ? (int)m : DBNull.Value;
}
