using Dapper;
using Glosowania.Data;

namespace Glosowania.Services;

// Ustawienia zjazdu (miasto, skład Komisji Skrutacyjnej) — wpisywane raz w panelu
// i podstawiane do każdego protokołu jako wartości domyślne. Komisja nadal może je
// nadpisać w formularzu konkretnego protokołu; nadpisanie nie zmienia ustawień.
public sealed record EventSettings(string? Miasto, string? Przewodniczacy, IReadOnlyList<string?> Czlonkowie);

public sealed class SettingsService(Db db)
{
    public const int LiczbaCzlonkow = 4;

    private const string KluczMiasto = "city";
    private const string KluczPrzewodniczacy = "commission_chair";
    private static string KluczCzlonka(int i) => $"commission_member_{i + 1}";

    public EventSettings Wczytaj()
    {
        using var connection = db.OpenConnection();
        var wartosci = connection.Query<(string Key, string Value)>("SELECT key, value FROM setting")
            .ToDictionary(r => r.Key, r => r.Value);

        string? Pobierz(string klucz) => wartosci.GetValueOrDefault(klucz);

        return new EventSettings(
            Pobierz(KluczMiasto),
            Pobierz(KluczPrzewodniczacy),
            Enumerable.Range(0, LiczbaCzlonkow).Select(i => Pobierz(KluczCzlonka(i))).ToList());
    }

    public void Zapisz(EventSettings ustawienia)
    {
        var pary = new List<(string Klucz, string? Wartosc)>
        {
            (KluczMiasto, ustawienia.Miasto),
            (KluczPrzewodniczacy, ustawienia.Przewodniczacy),
        };
        for (var i = 0; i < LiczbaCzlonkow; i++)
            pary.Add((KluczCzlonka(i), ustawienia.Czlonkowie.ElementAtOrDefault(i)));

        using var connection = db.OpenConnection();
        using var transaction = connection.BeginTransaction();
        foreach (var (klucz, wartosc) in pary)
        {
            // Puste pole = brak ustawienia (usuwamy wiersz), żeby nie trzymać pustych napisów.
            if (string.IsNullOrWhiteSpace(wartosc))
                connection.Execute("DELETE FROM setting WHERE key = @klucz", new { klucz }, transaction);
            else
                connection.Execute(
                    "INSERT INTO setting (key, value) VALUES (@klucz, @wartosc) " +
                    "ON CONFLICT (key) DO UPDATE SET value = excluded.value",
                    new { klucz, wartosc = wartosc.Trim() }, transaction);
        }
        transaction.Commit();
    }
}
