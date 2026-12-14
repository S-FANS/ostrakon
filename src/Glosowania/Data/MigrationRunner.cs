using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace Glosowania.Data;

// Migracje leżą jako EmbeddedResource w Data/Migrations/NNN_opis.sql i są aplikowane po kolei.
// Wersję ostatniej zastosowanej migracji trzymamy w PRAGMA user_version — natywny licznik
// SQLite, więc nie potrzeba do tego osobnej tabeli "schema_migrations".
public static partial class MigrationRunner
{
    [GeneratedRegex(@"\.(\d+)_[^.]+\.sql$")]
    private static partial Regex NumberPrefix();

    public static void Run(SqliteConnection connection)
    {
        var currentVersion = GetUserVersion(connection);
        var assembly = Assembly.GetExecutingAssembly();

        var migrations = assembly.GetManifestResourceNames()
            .Where(name => name.EndsWith(".sql"))
            .Select(name => (Name: name, Number: ExtractNumber(name)))
            .OrderBy(m => m.Number)
            .ToList();

        var zastosowano = false;
        foreach (var migration in migrations)
        {
            if (migration.Number <= currentVersion)
                continue;
            zastosowano = true;

            using var transaction = connection.BeginTransaction();

            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = ReadResource(assembly, migration.Name);
                command.ExecuteNonQuery();
            }

            using (var setVersion = connection.CreateCommand())
            {
                setVersion.Transaction = transaction;
                // PRAGMA nie przyjmuje parametrów — numer pochodzi z nazwy pliku migracji, nie od użytkownika.
                setVersion.CommandText = $"PRAGMA user_version = {migration.Number};";
                setVersion.ExecuteNonQuery();
            }

            transaction.Commit();
        }

        // Migracje przebudowujące tabele (np. 003: usunięcie ukrytego rowid) zostawiają
        // stare strony w pliku. VACUUM przepisuje plik od zera — bez tego pozostałości
        // starego układu (z kolejnością wstawiania) dałoby się odczytać z surowego pliku.
        // Poza transakcją, bo VACUUM w transakcji nie działa.
        if (zastosowano)
        {
            using var vacuum = connection.CreateCommand();
            vacuum.CommandText = "VACUUM;";
            vacuum.ExecuteNonQuery();
        }
    }

    private static int GetUserVersion(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA user_version;";
        return Convert.ToInt32(command.ExecuteScalar());
    }

    private static int ExtractNumber(string resourceName)
    {
        var match = NumberPrefix().Match(resourceName);
        if (!match.Success)
            throw new InvalidOperationException($"Nazwa migracji nie pasuje do wzorca NNN_opis.sql: {resourceName}");

        return int.Parse(match.Groups[1].Value);
    }

    private static string ReadResource(Assembly assembly, string resourceName)
    {
        using var stream = assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Brak zasobu: {resourceName}");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
