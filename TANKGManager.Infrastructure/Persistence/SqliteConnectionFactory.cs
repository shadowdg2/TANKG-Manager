using Microsoft.Data.Sqlite;

namespace TANKGManager.Infrastructure.Persistence;

/// <summary>
/// Fábrica de conexões SQLite com integridade referencial habilitada.
/// </summary>
public sealed class SqliteConnectionFactory
{
    public string ConnectionString { get; }

    public SqliteConnectionFactory(string connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new ArgumentException("A connection string não pode ser vazia.", nameof(connectionString));

        ConnectionString = connectionString;
    }

    /// <summary>
    /// Cria uma fábrica apontando para um arquivo SQLite local, garantindo a criação do diretório pai.
    /// </summary>
    public static SqliteConnectionFactory FromFilePath(string databaseFilePath)
    {
        if (string.IsNullOrWhiteSpace(databaseFilePath))
            throw new ArgumentException("O caminho do banco de dados é obrigatório.", nameof(databaseFilePath));

        var fullPath = Path.GetFullPath(databaseFilePath);
        var directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = fullPath,
            Mode = SqliteOpenMode.ReadWriteCreate
        };

        return new SqliteConnectionFactory(builder.ToString());
    }

    /// <summary>
    /// Abre uma nova conexão SQLite e ativa a verificação de chaves estrangeiras.
    /// </summary>
    public async Task<SqliteConnection> CreateOpenConnectionAsync(CancellationToken cancellationToken = default)
    {
        var connection = new SqliteConnection(ConnectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using var pragmaCommand = connection.CreateCommand();
        pragmaCommand.CommandText = "PRAGMA foreign_keys = ON;";
        await pragmaCommand.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);

        return connection;
    }
}
