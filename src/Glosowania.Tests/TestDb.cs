using Glosowania.Data;
using Glosowania.Services;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;

namespace Glosowania.Tests;

// Wspólna infrastruktura testowa: świeża baza plikowa + zaaplikowane migracje.
// Plikowa, nie ":memory:" — serwisy otwierają nowe połączenie na każde wywołanie
// (Db.OpenConnection), a współdzielone ":memory:" bez trzymanego jednego połączenia
// znika między wywołaniami.
public sealed class TestDb : IDisposable
{
    private readonly string _katalog;
    public Db Db { get; }
    public AuditLog AuditLog { get; }
    public string KeysDir => _katalog;

    public TestDb()
    {
        _katalog = Path.Combine(Path.GetTempPath(), $"glosowania-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_katalog);

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Glosowania"] = Path.Combine(_katalog, "test.db")
            })
            .Build();

        Db = new Db(config);
        using var connection = Db.OpenConnection();
        MigrationRunner.Run(connection);

        AuditLog = new AuditLog(Db);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_katalog))
            Directory.Delete(_katalog, recursive: true);
    }
}
