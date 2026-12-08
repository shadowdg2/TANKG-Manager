using System.Globalization;
using Microsoft.Data.Sqlite;
using TANKGManager.Core.Exceptions;
using TANKGManager.Core.Localization;
using TANKGManager.Core.Models;
using TANKGManager.Core.Repositories;

namespace TANKGManager.Infrastructure.Persistence;

/// <summary>
/// Implementação SQLite do repositório de backing tracks.
/// Só mexe no banco: nenhum método apaga ou altera arquivos no disco.
/// </summary>
public sealed class SqliteBackingTrackRepository : IBackingTrackRepository
{
    private const int SqliteConstraintErrorCode = 19;
    private const int SqliteForeignKeyErrorCode = 787; // SQLITE_CONSTRAINT_FOREIGNKEY
    private const string SelectColumns = "SELECT Id, TrackId, FilePath, OffsetMs, Volume, PreferredMode, IsOffline, AddedAt, ModeChosenByUser FROM BackingTracks";
    private readonly SqliteConnectionFactory _connectionFactory;

    public SqliteBackingTrackRepository(SqliteConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory ?? throw new ArgumentNullException(nameof(connectionFactory));
    }

    public async Task<BackingTrack> AddAsync(BackingTrack backingTrack, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(backingTrack);

        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO BackingTracks (Id, TrackId, FilePath, OffsetMs, Volume, PreferredMode, IsOffline, AddedAt, ModeChosenByUser)
            VALUES ($id, $trackId, $filePath, $offsetMs, $volume, $preferredMode, $isOffline, $addedAt, $modeChosen);
            """;
        BindParameters(cmd, backingTrack);

        try
        {
            await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            return backingTrack;
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == SqliteConstraintErrorCode)
        {
            throw TranslateConstraintError(ex, backingTrack);
        }
    }

    public async Task<BackingTrack?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = $"{SelectColumns} WHERE Id = $id;";
        cmd.Parameters.AddWithValue("$id", id.ToString());

        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        return await reader.ReadAsync(cancellationToken).ConfigureAwait(false)
            ? Map(reader)
            : null;
    }

    public async Task<IReadOnlyList<BackingTrack>> GetByTrackIdAsync(Guid trackId, CancellationToken cancellationToken = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = $"{SelectColumns} WHERE TrackId = $trackId ORDER BY AddedAt ASC, Id ASC;";
        cmd.Parameters.AddWithValue("$trackId", trackId.ToString());
        return await ReadAllAsync(cmd, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<BackingTrack>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = $"{SelectColumns} ORDER BY TrackId ASC, AddedAt ASC, Id ASC;";
        return await ReadAllAsync(cmd, cancellationToken).ConfigureAwait(false);
    }

    public async Task UpdateAsync(BackingTrack backingTrack, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(backingTrack);

        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            UPDATE BackingTracks
            SET TrackId = $trackId,
                FilePath = $filePath,
                OffsetMs = $offsetMs,
                Volume = $volume,
                PreferredMode = $preferredMode,
                IsOffline = $isOffline,
                AddedAt = $addedAt,
                ModeChosenByUser = $modeChosen
            WHERE Id = $id;
            """;
        BindParameters(cmd, backingTrack);

        try
        {
            var affected = await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            if (affected == 0)
                throw new EntityNotFoundException($"Backing track '{backingTrack.Id}' não encontrada para atualização.");
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == SqliteConstraintErrorCode)
        {
            throw TranslateConstraintError(ex, backingTrack);
        }
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "DELETE FROM BackingTracks WHERE Id = $id;";
        cmd.Parameters.AddWithValue("$id", id.ToString());
        await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Música inexistente (chave estrangeira) vira EntityNotFound; o resto (mesmo arquivo já
    /// vinculado à música, Id repetido) vira DuplicateEntity.
    /// </summary>
    private static Exception TranslateConstraintError(SqliteException ex, BackingTrack backingTrack)
    {
        if (ex.SqliteExtendedErrorCode == SqliteForeignKeyErrorCode)
            return new EntityNotFoundException($"Música '{backingTrack.TrackId}' não encontrada para vincular a backing track.");

        return new DuplicateEntityException(Loc.T("Err_BackingDuplicate", backingTrack.FilePath), ex);
    }

    private static async Task<IReadOnlyList<BackingTrack>> ReadAllAsync(SqliteCommand cmd, CancellationToken cancellationToken)
    {
        var result = new List<BackingTrack>();
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            result.Add(Map(reader));
        }

        return result;
    }

    private static void BindParameters(SqliteCommand cmd, BackingTrack backingTrack)
    {
        cmd.Parameters.AddWithValue("$id", backingTrack.Id.ToString());
        cmd.Parameters.AddWithValue("$trackId", backingTrack.TrackId.ToString());
        cmd.Parameters.AddWithValue("$filePath", backingTrack.FilePath);
        cmd.Parameters.AddWithValue("$offsetMs", backingTrack.OffsetMs);
        cmd.Parameters.AddWithValue("$volume", (double)backingTrack.Volume);
        cmd.Parameters.AddWithValue("$preferredMode", (int)backingTrack.PreferredMode);
        cmd.Parameters.AddWithValue("$isOffline", backingTrack.IsOffline ? 1 : 0);
        cmd.Parameters.AddWithValue("$addedAt", backingTrack.AddedAt.ToString("O", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$modeChosen", backingTrack.IsModeChosenByUser ? 1 : 0);
    }

    private static BackingTrack Map(SqliteDataReader reader)
    {
        return new BackingTrack(
            id: Guid.Parse(reader.GetString(0)),
            trackId: Guid.Parse(reader.GetString(1)),
            filePath: reader.GetString(2),
            offsetMs: reader.GetInt64(3),
            volume: (float)reader.GetDouble(4),
            preferredMode: (AudioSourceMode)reader.GetInt32(5),
            isOffline: reader.GetInt32(6) != 0,
            addedAt: DateTimeOffset.Parse(reader.GetString(7), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
            isModeChosenByUser: reader.GetInt32(8) != 0);
    }
}
