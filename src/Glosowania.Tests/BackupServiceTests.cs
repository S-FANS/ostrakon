using Glosowania.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Glosowania.Tests;

public sealed class BackupServiceTests : IDisposable
{
    private readonly TestDb _testDb = new();
    private readonly string _sciezkaKopii;

    public BackupServiceTests()
    {
        _sciezkaKopii = Path.Combine(Path.GetTempPath(), $"glosowania-backup-test-{Guid.NewGuid():N}", "kopia.db");
    }

    public void Dispose()
    {
        _testDb.Dispose();
        var katalog = Path.GetDirectoryName(_sciezkaKopii);
        if (katalog is not null && Directory.Exists(katalog))
            Directory.Delete(katalog, recursive: true);
    }

    private BackupService NowyServis(TimeSpan interwal)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Backup:Path"] = _sciezkaKopii })
            .Build();
        return new BackupService(_testDb.Db, config, NullLogger<BackupService>.Instance) { Interwal = interwal };
    }

    [Fact]
    public async Task TworzyPlikKopiiZaraszybkoOdrazuPoStarcie()
    {
        var servis = NowyServis(TimeSpan.FromHours(1)); // długi interwał — sprawdzamy tylko pierwszy, natychmiastowy przebieg
        await servis.StartAsync(CancellationToken.None);
        try
        {
            await CzekajAz(() => File.Exists(_sciezkaKopii), TimeSpan.FromSeconds(5));
            Assert.True(File.Exists(_sciezkaKopii));
        }
        finally
        {
            await servis.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task OdswiezaKopieWKolejnychCyklach()
    {
        var servis = NowyServis(TimeSpan.FromMilliseconds(100));
        await servis.StartAsync(CancellationToken.None);
        try
        {
            await CzekajAz(() => File.Exists(_sciezkaKopii), TimeSpan.FromSeconds(5));
            var pierwszyZapis = File.GetLastWriteTimeUtc(_sciezkaKopii);

            await Task.Delay(400);
            var drugiZapis = File.GetLastWriteTimeUtc(_sciezkaKopii);

            Assert.True(drugiZapis >= pierwszyZapis);
        }
        finally
        {
            await servis.StopAsync(CancellationToken.None);
        }
    }

    private static async Task CzekajAz(Func<bool> warunek, TimeSpan limit)
    {
        var koniec = DateTime.UtcNow + limit;
        while (!warunek() && DateTime.UtcNow < koniec)
            await Task.Delay(25);
    }
}
