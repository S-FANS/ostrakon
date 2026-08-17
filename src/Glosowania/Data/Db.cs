using Microsoft.Data.Sqlite;

namespace Glosowania.Data;

// Fabryka połączeń SQLite. Jedno połączenie na żądanie/operację — SQLite jest lokalnym
// plikiem, nie serwerem, więc trzymanie puli połączeń nie ma tu sensu (skala: sekcja 3 CLAUDE.md).
public sealed class Db(IConfiguration configuration)
{
    private readonly string _connectionString = BuildConnectionString(configuration);

    private static string BuildConnectionString(IConfiguration configuration)
    {
        var dataSource = configuration.GetConnectionString("Glosowania")
            ?? throw new InvalidOperationException("Brak connection string 'Glosowania' w konfiguracji.");

        var directory = Path.GetDirectoryName(Path.GetFullPath(dataSource));
        if (directory is not null)
            Directory.CreateDirectory(directory);

        return new SqliteConnectionStringBuilder { DataSource = dataSource }.ToString();
    }

    public SqliteConnection OpenConnection()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var pragma = connection.CreateCommand();
        // WAL: czytelnicy (np. licznik SSE) nie blokują zapisu głosów.
        pragma.CommandText = "PRAGMA journal_mode = WAL; PRAGMA busy_timeout = 5000;";
        pragma.ExecuteNonQuery();

        return connection;
    }
}
