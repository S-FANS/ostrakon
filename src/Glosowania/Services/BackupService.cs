using Glosowania.Data;
using Microsoft.Extensions.Hosting;

namespace Glosowania.Services;

// VACUUM INTO tworzy ATOMOWY snapshot całej bazy do osobnego pliku bez zatrzymywania
// aplikacji (CLAUDE.md sekcja 8) — operator powinien wskazać ścieżkę na DRUGIM nośniku
// (appsettings "Backup:Path"), żeby awaria jednego dysku nie zabrała bazy i kopii naraz.
//
// VACUUM INTO odmawia zapisu, jeśli plik docelowy już istnieje, więc usuwamy poprzednią
// kopię tuż przed każdym przebiegiem. To jeden rolling snapshot (nadpisywany co 15 s),
// nie rosnący archiwum — przy kilkunastu głosowaniach dziennie archiwizacja zapchałaby dysk.
public sealed class BackupService(Db db, IConfiguration configuration, ILogger<BackupService> logger) : BackgroundService
{
    public TimeSpan Interwal { get; init; } = TimeSpan.FromSeconds(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var sciezkaKopii = Path.GetFullPath(configuration["Backup:Path"] ?? "App_Data/backup/glosowania-backup.db");
        Directory.CreateDirectory(Path.GetDirectoryName(sciezkaKopii)!);

        while (!stoppingToken.IsCancellationRequested)
        {
            WykonajKopie(sciezkaKopii);

            try
            {
                await Task.Delay(Interwal, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private void WykonajKopie(string sciezkaKopii)
    {
        try
        {
            if (File.Exists(sciezkaKopii))
                File.Delete(sciezkaKopii);

            using var connection = db.OpenConnection();
            using var command = connection.CreateCommand();
            // VACUUM INTO nie przyjmuje nazwy pliku jako parametru SQL — ścieżka pochodzi
            // z konfiguracji serwera (appsettings), nigdy od użytkownika.
            command.CommandText = $"VACUUM INTO '{sciezkaKopii.Replace("'", "''")}';";
            command.ExecuteNonQuery();
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Kopia zapasowa (VACUUM INTO) nie powiodła się w tym cyklu.");
        }
    }
}
