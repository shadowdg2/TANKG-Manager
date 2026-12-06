using TANKGManager.Core.Models;
using TANKGManager.Infrastructure.Persistence;

namespace TANKGManager.Tests.Persistence;

public sealed class SqliteMappingRepositoryTests
{
    [Fact]
    public async Task MappingRepository_CRUD_WorksCorrectly()
    {
        var db = new TempSqliteDatabase();
        await db.InitializeAsync();
        var trackRepo = new SqliteTrackRepository(db.ConnectionFactory);
        var repo = new SqliteMappingRepository(db.ConnectionFactory);
        
        var track = new Track(Guid.NewGuid(), "test.mp3", "hash1", "Title", "Artist", "Album", 1, 10000, false, DateTimeOffset.Now);
        await trackRepo.AddAsync(track);

        // 1. Add mappings
        var m1 = new MappingEvent(Guid.NewGuid(), track.Id, 0, MidiActionType.ProgramChange, 1, 1);
        var m2 = new MappingEvent(Guid.NewGuid(), track.Id, 5000, MidiActionType.ProgramChange, 1, 2);
        var m3 = new MappingEvent(Guid.NewGuid(), track.Id, 2500, MidiActionType.ProgramChange, 2, 1);

        await repo.AddAsync(m1);
        await repo.AddAsync(m2);
        await repo.AddAsync(m3);

        // 2. Get and Verify Order
        var list = await repo.GetByTrackIdAsync(track.Id);
        Assert.Equal(3, list.Count);
        Assert.Equal(0, list[0].TimestampMs);
        Assert.Equal(2500, list[1].TimestampMs);
        Assert.Equal(5000, list[2].TimestampMs);

        // 3. Update
        var updated = new MappingEvent(m2.Id, track.Id, 6000, MidiActionType.ProgramChange, 9, 4);
        await repo.UpdateAsync(updated);
        
        var listAfterUpdate = await repo.GetByTrackIdAsync(track.Id);
        var match = listAfterUpdate.First(m => m.Id == m2.Id);
        Assert.Equal(6000, match.TimestampMs);
        Assert.Equal(9, match.Bank);
        Assert.Equal(4, match.Position);
        Assert.Equal(35, match.ProgramNumber);

        // 4. Delete
        await repo.DeleteAsync(m1.Id);
        var listAfterDelete = await repo.GetByTrackIdAsync(track.Id);
        Assert.Equal(2, listAfterDelete.Count);
        Assert.DoesNotContain(listAfterDelete, m => m.Id == m1.Id);
    }

    [Fact]
    public async Task MappingRepository_ReplaceTrackMappings_WorksInTransaction()
    {
        var db = new TempSqliteDatabase();
        await db.InitializeAsync();
        var trackRepo = new SqliteTrackRepository(db.ConnectionFactory);
        var repo = new SqliteMappingRepository(db.ConnectionFactory);
        
        var track = new Track(Guid.NewGuid(), "test.mp3", "hash1", "Title", "Artist", "Album", 1, 10000, false, DateTimeOffset.Now);
        await trackRepo.AddAsync(track);

        await repo.AddAsync(new MappingEvent(Guid.NewGuid(), track.Id, 100, MidiActionType.ProgramChange, 1, 1));
        
        var newList = new List<MappingEvent>
        {
            new MappingEvent(Guid.NewGuid(), track.Id, 0, MidiActionType.ProgramChange, 5, 1),
            new MappingEvent(Guid.NewGuid(), track.Id, 1000, MidiActionType.ProgramChange, 5, 2)
        };

        await repo.ReplaceTrackMappingsAsync(track.Id, newList);

        var result = await repo.GetByTrackIdAsync(track.Id);
        Assert.Equal(2, result.Count);
        Assert.Equal(0, result[0].TimestampMs);
        Assert.Equal(5, result[0].Bank);
    }

    [Fact]
    public async Task MappingRepository_CascadeDelete_WhenTrackIsRemoved()
    {
        var db = new TempSqliteDatabase();
        await db.InitializeAsync();
        var trackRepo = new SqliteTrackRepository(db.ConnectionFactory);
        var mappingRepo = new SqliteMappingRepository(db.ConnectionFactory);

        var track = new Track(Guid.NewGuid(), "test.mp3", "hash1", "Title", "Artist", "Album", 1, 10000, false, DateTimeOffset.Now);
        await trackRepo.AddAsync(track);

        await mappingRepo.AddAsync(new MappingEvent(Guid.NewGuid(), track.Id, 0, MidiActionType.ProgramChange, 1, 1));
        
        var before = await mappingRepo.GetByTrackIdAsync(track.Id);
        Assert.Single(before);

        await trackRepo.DeleteAsync(track.Id);

        var after = await mappingRepo.GetByTrackIdAsync(track.Id);
        Assert.Empty(after);
    }
}
