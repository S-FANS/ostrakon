using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace Glosowania.Tests;

// Uruchamia prawdziwą aplikację (Program.cs) w pamięci na potrzeby testów integracyjnych
// przez HTTP — świeża, izolowana baza na tymczasowym pliku, żeby testy nie dzieliły stanu
// z bazą używaną do ręcznego uruchamiania (`dotnet run`) ani między sobą.
public sealed class GlosowaniaTestFactory : WebApplicationFactory<Program>
{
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
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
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
