using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Glosowania.Tests;

// Uruchamia prawdziwą aplikację (Program.cs) w pamięci na potrzeby testów integracyjnych
// przez HTTP — świeża, izolowana baza na tymczasowym pliku, żeby testy nie dzieliły stanu
// z bazą używaną do ręcznego uruchamiania (`dotnet run`) ani między sobą.
public sealed class GlosowaniaTestFactory : WebApplicationFactory<Program>
{
    // Nagłówek tylko dla testów: udaje adres IP klienta. Serwer testowy (TestServer) nie ma
    // prawdziwego połączenia TCP, więc bez tego RemoteIpAddress byłby pusty. Domyślnie
    // żądanie "przychodzi z tego komputera" (jak operator przy laptopie).
    public const string NaglowekAdresuKlienta = "X-Test-Adres-Klienta";

    private readonly string _katalogRoboczy =
        Path.Combine(Path.GetTempPath(), $"glosowania-webtest-{Guid.NewGuid():N}");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        Directory.CreateDirectory(_katalogRoboczy);
        builder.UseEnvironment("Development");
        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Glosowania"] = Path.Combine(_katalogRoboczy, "test.db"),
                ["Backup:Path"] = Path.Combine(_katalogRoboczy, "backup.db")
            });
        });
        builder.ConfigureServices(services => services.AddSingleton<IStartupFilter, AdresKlientaFilter>());
    }

    private sealed class AdresKlientaFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, dalej) =>
            {
                context.Connection.RemoteIpAddress =
                    context.Request.Headers.TryGetValue(NaglowekAdresuKlienta, out var adres)
                        ? IPAddress.Parse(adres.ToString())
                        : IPAddress.Loopback;
                await dalej(context);
            });
            next(app);
        };
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        // Pula Microsoft.Data.Sqlite trzyma plik bazy otwarty także po zatrzymaniu aplikacji —
        // bez tego Directory.Delete po cichu zawodził i katalogi zostawały w %TEMP% (jak w TestDb).
        SqliteConnection.ClearAllPools();
        if (!Directory.Exists(_katalogRoboczy))
            return;

        try
        {
            Directory.Delete(_katalogRoboczy, recursive: true);
        }
        catch (IOException)
        {
            // Plik bazy bywa jeszcze przez chwilę zwalniany przez SQLite po Dispose — nie krytyczne w testach.
        }
    }
}
