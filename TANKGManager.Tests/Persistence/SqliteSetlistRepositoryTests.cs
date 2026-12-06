using TANKGManager.Core.Exceptions;
using TANKGManager.Core.Models;
using TANKGManager.Infrastructure.Persistence;

namespace TANKGManager.Tests.Persistence;

public sealed class SqliteSetlistRepositoryTests
{
    private static Track NewTrack(string title)
    {
        var id = Guid.NewGuid();
        return new Track(
            id,
            $@"C:\Music\{id:N}.wav",
            $"hash-{id:N}",
            title,
            "Artist",
            "Album",
            1,
            120_000,
            false,
            DateTimeOffset.UtcNow);
    }

    [Fact]
    public async Task SetlistAndTracks_PreservesOrderAndPersistsAcrossReopen()
    {
        var db = new TempSqliteDatabase();
        await db.InitializeAsync();
        try
        {
            var trackRepo = new SqliteTrackRepository(db.ConnectionFactory);
            var setlistRepo = new SqliteSetlistRepository(db.ConnectionFactory);

            var t1 = await trackRepo.AddAsync(NewTrack("Intro"));
            var t2 = await trackRepo.AddAsync(NewTrack("Verse"));
            var t3 = await trackRepo.AddAsync(NewTrack("Outro"));

            var setlist = await setlistRepo.AddAsync(new Setlist(Guid.NewGuid(), "Show Sexta", DateTimeOffset.UtcNow));
            await setlistRepo.AddTrackAsync(setlist.Id, t1.Id);
            await setlistRepo.AddTrackAsync(setlist.Id, t2.Id);
            await setlistRepo.AddTrackAsync(setlist.Id, t3.Id);

            // Reabrir banco em nova fábrica
            var reopened = new SqliteSetlistRepository(SqliteConnectionFactory.FromFilePath(db.DatabaseFilePath));
            var loadedSetlist = await reopened.GetByIdAsync(setlist.Id);
            var tracks = await reopened.GetTracksAsync(setlist.Id);

            Assert.NotNull(loadedSetlist);
            Assert.Equal("Show Sexta", loadedSetlist!.Name);
            Assert.Equal(3, tracks.Count);
            Assert.Equal(t1.Id, tracks[0].TrackId);
            Assert.Equal(0, tracks[0].Position);
            Assert.Equal(t2.Id, tracks[1].TrackId);
            Assert.Equal(1, tracks[1].Position);
            Assert.Equal(t3.Id, tracks[2].TrackId);
            Assert.Equal(2, tracks[2].Position);

            // Reordenar: t3, t1, t2
            await reopened.ReorderTracksAsync(setlist.Id, [t3.Id, t1.Id, t2.Id]);
            var reordered = await reopened.GetTracksAsync(setlist.Id);
            Assert.Equal([t3.Id, t1.Id, t2.Id], reordered.Select(x => x.TrackId).ToArray());
            Assert.Equal([0, 1, 2], reordered.Select(x => x.Position).ToArray());

            // Remover item do meio e validar compactação de posições
            await reopened.RemoveTrackAsync(setlist.Id, t1.Id);
            var afterRemove = await reopened.GetTracksAsync(setlist.Id);
            Assert.Equal([t3.Id, t2.Id], afterRemove.Select(x => x.TrackId).ToArray());
            Assert.Equal([0, 1], afterRemove.Select(x => x.Position).ToArray());
        }
        finally
        {
            await db.DisposeAsync();
        }
    }

    [Fact]
    public async Task SetlistRepository_EnforcesIntegrityAndRejectsDuplicates()
    {
        var db = new TempSqliteDatabase();
        await db.InitializeAsync();
        try
        {
            var trackRepo = new SqliteTrackRepository(db.ConnectionFactory);
            var setlistRepo = new SqliteSetlistRepository(db.ConnectionFactory);

            var track = await trackRepo.AddAsync(NewTrack("Song A"));
            var setlist = await setlistRepo.AddAsync(new Setlist(Guid.NewGuid(), "Ensaio", DateTimeOffset.UtcNow));

            // Nome duplicado (case-insensitive)
            await Assert.ThrowsAsync<DuplicateEntityException>(
                () => setlistRepo.AddAsync(new Setlist(Guid.NewGuid(), "ensaio", DateTimeOffset.UtcNow)));

            // Música inexistente ou setlist inexistente
            await Assert.ThrowsAsync<EntityNotFoundException>(
                () => setlistRepo.AddTrackAsync(setlist.Id, Guid.NewGuid()));
            await Assert.ThrowsAsync<EntityNotFoundException>(
                () => setlistRepo.AddTrackAsync(Guid.NewGuid(), track.Id));

            // Música duplicada na mesma setlist
            await setlistRepo.AddTrackAsync(setlist.Id, track.Id);
            await Assert.ThrowsAsync<DuplicateEntityException>(
                () => setlistRepo.AddTrackAsync(setlist.Id, track.Id));

            // Reordenação inválida
            await Assert.ThrowsAsync<ArgumentException>(
                () => setlistRepo.ReorderTracksAsync(setlist.Id, [track.Id, track.Id]));

            // Excluir música deve remover associação em SetlistTracks via CASCADE
            await trackRepo.DeleteAsync(track.Id);
            var remaining = await setlistRepo.GetTracksAsync(setlist.Id);
            Assert.Empty(remaining);
        }
        finally
        {
            await db.DisposeAsync();
        }
    }
}
