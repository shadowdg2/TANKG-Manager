using TANKGManager.Infrastructure.Persistence;

namespace TANKGManager.Tests.Persistence;

/// <summary>
/// Cria um banco SQLite temporário por teste, garantindo isolamento e remoção ao final.
/// </summary>
public sealed class TempSqliteDatabase : IAsyncLifetime
{
    public string DatabaseFilePath { get; }
    public SqliteConnectionFactory ConnectionFactory { get; }
    public DatabaseInitializer Initializer { get; }

    public TempSqliteDatabase()
    {
        DatabaseFilePath = Path.Combine(Path.GetTempPath(), $"tankg_test_{Guid.NewGuid():N}.db");
        ConnectionFactory = SqliteConnectionFactory.FromFilePath(DatabaseFilePath);
        Initializer = new DatabaseInitializer(ConnectionFactory);
    }

    public Task InitializeAsync() => Initializer.InitializeAsync();

    public Task DisposeAsync()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (File.Exists(DatabaseFilePath))
        {
            File.Delete(DatabaseFilePath);
        }

        return Task.CompletedTask;
    }
}
