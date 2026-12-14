using Microsoft.Data.Sqlite;

namespace Glosowania.Data;

// Fabryka połączeń SQLite. Jedno połączenie na żądanie/operację — SQLite jest lokalnym
// plikiem, nie serwerem (skala: sekcja 3 CLAUDE.md).
public sealed class Db(IConfiguration configuration)
{
    private readonly string _connectionString = BuildConnectionString(configuration);
    private volatile bool _przebudowaZalegla;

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
        // journal_mode = DELETE, NIE WAL (niezmiennik I11). Plik -wal przechowuje KAŻDĄ
        // zatwierdzoną transakcję jako kolejne ramki stron, w kolejności zapisu, aż do
        // checkpointu. Oddanie głosu to jedna transakcja zmieniająca naraz stronę
        // token_usage (z token_id) i stronę ballot/ballot_choice (z treścią) — kopia pliku
        // -wal zrobiona w trakcie zjazdu łączyłaby więc token z głosem. Dziennik DELETE
        // istnieje tylko na czas trwania transakcji i jest kasowany przy zatwierdzeniu.
        // Koszt: czytelnicy (licznik SSE) chwilowo czekają na zapis — przy 30 osobach
        // i ~0,5 żądania/s niezauważalne (busy_timeout).
        //
        // secure_delete = ON: usunięte/przeniesione rekordy są nadpisywane zerami, a nie
        // zostawiane w wolnych stronach pliku, z których dałoby się odczytać stare układy.
        pragma.CommandText = "PRAGMA journal_mode = DELETE; PRAGMA secure_delete = ON; PRAGMA busy_timeout = 5000;";
        pragma.ExecuteNonQuery();

        return connection;
    }

    // VACUUM przepisuje cały plik od zera, wstawiając rekordy w porządku KLUCZA (losowego).
    // Bez tego fizyczne położenie rekordów na stronie B-drzewa (SQLite przydziela miejsce
    // od końca strony, w kolejności wstawiania) zdradzałoby w surowym pliku kolejność
    // oddawania głosów — i to samo w token_usage, co pozwalałoby złożyć jedno z drugim.
    // Wołane po zamknięciu każdego głosowania (VotingService.Close), więc plik bazy
    // archiwizowany po zjeździe nie niesie tej informacji (I11).
    //
    // Zwraca false, gdy baza była zajęta dłużej niż busy_timeout; wtedy BackupService
    // ponawia próbę w każdym cyklu (PrzebudujJesliZalegle), aż się uda.
    public bool PrzebudujPlik()
    {
        try
        {
            using var connection = OpenConnection();
            using var vacuum = connection.CreateCommand();
            vacuum.CommandText = "VACUUM;";
            vacuum.ExecuteNonQuery();
            _przebudowaZalegla = false;
            return true;
        }
        catch (SqliteException)
        {
            _przebudowaZalegla = true;
            return false;
        }
    }

    public bool PrzebudowaZalegla => _przebudowaZalegla;
}
