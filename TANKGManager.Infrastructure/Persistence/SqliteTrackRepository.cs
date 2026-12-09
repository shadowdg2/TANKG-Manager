using System.Globalization;
using Microsoft.Data.Sqlite;
using TANKGManager.Core.Exceptions;
using TANKGManager.Core.Models;
using TANKGManager.Core.Repositories;
using TANKGManager.Core.Localization;

namespace TANKGManager.Infrastructure.Persistence;

/// <summary>
/// Implementação SQLite do repositório de músicas.
/// </summary>
public sealed class SqliteTrackRepository : ITrackRepository
{
    private const int SqliteConstraintErrorCode = 19;
    private readonly SqliteConnectionFactory _connectionFactory;

    public SqliteTrackRepository(SqliteConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory ?? throw new ArgumentNullException(nameof(connectionFactory));
    }

    public async Task<Track> AddAsync(Track track, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(track);

        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO Tracks (Id, FilePath, FileHash, Title, Artist, Album, TrackNumber, DurationMs, IsOffline, AddedAt, Tuning, Bpm, CountInMode)
            VALUES ($id, $filePath, $fileHash, $title, $artist, $album, $trackNumber, $durationMs, $isOffline, $addedAt, $tuning, $bpm, $countInMode);
            """;
        BindTrackParameters(cmd, track);

        try
        {
            await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            return track;
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == SqliteConstraintErrorCode)
        {
            throw new DuplicateEntityException(
                Loc.T("Err_TrackDuplicate", track.FilePath), ex);
        }
    }

    public async Task<Track?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT Id, FilePath, FileHash, Title, Artist, Album, TrackNumber, DurationMs, IsOffline, AddedAt, Tuning, Bpm, CountInMode
            FROM Tracks
            WHERE Id = $id;
            """;
        cmd.Parameters.AddWithValue("$id", id.ToString());

        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        return await reader.ReadAsync(cancellationToken).ConfigureAwait(false)
            ? MapTrack(reader)
            : null;
    }

    public async Task<Track?> GetByFilePathAsync(string filePath, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            return null;

        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT Id, FilePath, FileHash, Title, Artist, Album, TrackNumber, DurationMs, IsOffline, AddedAt, Tuning, Bpm, CountInMode
            FROM Tracks
            WHERE FilePath = $filePath;
            """;
        cmd.Parameters.AddWithValue("$filePath", filePath.Trim());

        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        return await reader.ReadAsync(cancellationToken).ConfigureAwait(false)
            ? MapTrack(reader)
            : null;
    }

    public async Task<Track?> GetByFileHashAsync(string fileHash, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(fileHash))
            return null;

        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT Id, FilePath, FileHash, Title, Artist, Album, TrackNumber, DurationMs, IsOffline, AddedAt, Tuning, Bpm, CountInMode
            FROM Tracks
            WHERE FileHash = $fileHash;
            """;
        cmd.Parameters.AddWithValue("$fileHash", fileHash.Trim());

        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        return await reader.ReadAsync(cancellationToken).ConfigureAwait(false)
            ? MapTrack(reader)
            : null;
    }

    public async Task<IReadOnlyList<Track>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT Id, FilePath, FileHash, Title, Artist, Album, TrackNumber, DurationMs, IsOffline, AddedAt, Tuning, Bpm, CountInMode
            FROM Tracks
            ORDER BY Artist COLLATE NOCASE, Album COLLATE NOCASE, COALESCE(TrackNumber, 2147483647), Title COLLATE NOCASE;
            """;

        var tracks = new List<Track>();
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            tracks.Add(MapTrack(reader));
        }

        return tracks;
    }

    public async Task UpdateAsync(Track track, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(track);

        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            UPDATE Tracks
            SET FilePath = $filePath,
                FileHash = $fileHash,
                Title = $title,
                Artist = $artist,
                Album = $album,
                TrackNumber = $trackNumber,
                DurationMs = $durationMs,
                IsOffline = $isOffline,
                AddedAt = $addedAt,
                Tuning = $tuning,
                Bpm = $bpm,
                CountInMode = $countInMode
            WHERE Id = $id;
            """;
        BindTrackParameters(cmd, track);

        try
        {
            var affected = await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            if (affected == 0)
                throw new EntityNotFoundException($"Música '{track.Id}' não encontrada para atualização.");
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == SqliteConstraintErrorCode)
        {
            throw new DuplicateEntityException(
                $"Conflito de unicidade ao atualizar a música '{track.Title}'.", ex);
        }
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "DELETE FROM Tracks WHERE Id = $id;";
        cmd.Parameters.AddWithValue("$id", id.ToString());
        await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static void BindTrackParameters(SqliteCommand cmd, Track track)
    {
        cmd.Parameters.AddWithValue("$id", track.Id.ToString());
        cmd.Parameters.AddWithValue("$filePath", track.FilePath);
        cmd.Parameters.AddWithValue("$fileHash", track.FileHash);
        cmd.Parameters.AddWithValue("$title", track.Title);
        cmd.Parameters.AddWithValue("$artist", track.Artist);
        cmd.Parameters.AddWithValue("$album", track.Album);
        cmd.Parameters.AddWithValue("$trackNumber", (object?)track.TrackNumber ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$durationMs", track.DurationMs);
        cmd.Parameters.AddWithValue("$isOffline", track.IsOffline ? 1 : 0);
        cmd.Parameters.AddWithValue("$addedAt", track.AddedAt.ToString("O", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$tuning", (object?)track.Tuning ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$bpm", (object?)track.Bpm ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$countInMode", (int)track.CountInMode);
    }

    private static Track MapTrack(SqliteDataReader reader)
    {
        return new Track(
            id: Guid.Parse(reader.GetString(0)),
            filePath: reader.GetString(1),
            fileHash: reader.GetString(2),
            title: reader.GetString(3),
            artist: reader.GetString(4),
            album: reader.GetString(5),
            trackNumber: reader.IsDBNull(6) ? null : reader.GetInt32(6),
            durationMs: reader.GetInt64(7),
            isOffline: reader.GetInt32(8) != 0,
            addedAt: DateTimeOffset.Parse(reader.GetString(9), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
            tuning: reader.IsDBNull(10) ? null : reader.GetString(10),
            bpm: reader.IsDBNull(11) ? null : reader.GetDouble(11),
            countInMode: (CountInMode)reader.GetInt32(12));
    }

    /// <summary>
    /// Define a mesma afinação para várias músicas de uma vez (ex.: um álbum inteiro), numa só
    /// transação. null = sem afinação. Ids que não existem são ignorados.
    /// </summary>
    public async Task SetTuningAsync(IReadOnlyCollection<Guid> trackIds, string? tuning, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(trackIds);
        if (trackIds.Count == 0) return;

        var normalized = GuitarTuning.Normalize(tuning);

        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        foreach (var id in trackIds)
        {
            await using var cmd = connection.CreateCommand();
            cmd.Transaction = transaction;
            cmd.CommandText = "UPDATE Tracks SET Tuning = $tuning WHERE Id = $id;";
            cmd.Parameters.AddWithValue("$tuning", (object?)normalized ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$id", id.ToString());
            await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Grava o BPM e a escolha de contagem de uma música (botão direito → BPM...).</summary>
    public async Task SetBpmAsync(Guid trackId, double? bpm, CountInMode countInMode, CancellationToken cancellationToken = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "UPDATE Tracks SET Bpm = $bpm, CountInMode = $countInMode WHERE Id = $id;";
        cmd.Parameters.AddWithValue("$bpm", (object?)CountIn.NormalizeBpm(bpm) ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$countInMode", (int)(Enum.IsDefined(countInMode) ? countInMode : CountInMode.FollowGeneral));
        cmd.Parameters.AddWithValue("$id", trackId.ToString());
        var affected = await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        if (affected == 0)
            throw new EntityNotFoundException($"Música '{trackId}' não encontrada.");
    }
}
