using Glosowania.Data;
using Microsoft.Extensions.Hosting;

namespace Glosowania.Services;

// VACUUM INTO tworzy ATOMOWY snapshot całej bazy do osobnego pliku bez zatrzymywania
// aplikacji (CLAUDE.md sekcja 8) — operator powinien wskazać ścieżkę na DRUGIM nośniku
// (appsettings "Backup:Path"), żeby awaria jednego dysku nie zabrała bazy i kopii naraz.
//
// VACUUM INTO odmawia zapisu, jeśli plik docelowy już istnieje, więc piszemy do pliku
// tymczasowego i dopiero GOTOWĄ kopię podmieniamy za poprzednią. Kolejność ma znaczenie:
// gdyby najpierw kasować starą kopię, awaria VACUUM (wyjęty pendrive, pełny dysk)
// zostawiałaby nas bez żadnej kopii. To jeden rolling snapshot (nadpisywany co 15 s),
// nie rosnące archiwum — przy kilkunastu głosowaniach dziennie archiwizacja zapchałaby dysk.
//
// VACUUM INTO zapisuje rekordy w porządku klucza, więc kopia nie niesie fizycznej
// kolejności wstawiania kart (I11) nawet w trakcie otwartego głosowania.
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
            PonowPrzebudoweJesliZalegla();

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
            var tymczasowa = sciezkaKopii + ".tmp";
            if (File.Exists(tymczasowa))
                File.Delete(tymczasowa);

            using (var connection = db.OpenConnection())
            using (var command = connection.CreateCommand())
            {
                // VACUUM INTO nie przyjmuje nazwy pliku jako parametru SQL — ścieżka pochodzi
                // z konfiguracji serwera (appsettings), nigdy od użytkownika.
                command.CommandText = $"VACUUM INTO '{tymczasowa.Replace("'", "''")}';";
                command.ExecuteNonQuery();
            }

            File.Move(tymczasowa, sciezkaKopii, overwrite: true);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Kopia zapasowa (VACUUM INTO) nie powiodła się w tym cyklu.");
        }
    }

    // Przebudowa pliku po zamknięciu głosowania (Db.PrzebudujPlik, I11) mogła się nie udać,
    // jeśli baza była akurat zajęta — ponawiamy ją tutaj, aż się powiedzie.
    private void PonowPrzebudoweJesliZalegla()
    {
        if (db.PrzebudowaZalegla && !db.PrzebudujPlik())
            logger.LogWarning("Przebudowa pliku bazy (VACUUM) po zamknięciu głosowania wciąż się nie udała — ponowię w kolejnym cyklu.");
    }
}
